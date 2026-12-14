using System.Security.Cryptography;
using System.Text;
using Microsoft.Data.Sqlite;
using MyGym.Core;

namespace MyGym.Infrastructure.Persistence;

public sealed class SqliteDatabase : IDataStartup
{
    private static readonly Lazy<bool> NativeProvider = new(() =>
    {
        SQLitePCL.Batteries_V2.Init();
        return true;
    });
    private readonly string _path;
    private readonly string _connectionString;
    private readonly SemaphoreSlim _access = new(1);
    private readonly Action<SqliteConnection, SqliteTransaction>? _seed;
    private readonly bool _demo;
    private bool _initialized;

    public SqliteDatabase(string path, bool demo = false, Action<SqliteConnection, SqliteTransaction>? seed = null)
    {
        _ = NativeProvider.Value;
        _path = Path.GetFullPath(path);
        _demo = demo;
        _seed = seed;
        _connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = _path, ForeignKeys = true, Pooling = false, DefaultTimeout = 5
        }.ToString();
    }

    public Task InitializeAsync(CancellationToken ct = default) => ExecuteAsync((_, _) => true, ct);

    public async Task<T> ExecuteAsync<T>(Func<SqliteConnection, SqliteTransaction, T> operation, CancellationToken ct)
    {
        await _access.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            return await Task.Run(() =>
            {
                ct.ThrowIfCancellationRequested();
                Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
                using var connection = new SqliteConnection(_connectionString);
                connection.Open();
                if (!_initialized)
                {
                    Migrate(connection);
                    _initialized = true;
                }
                using var transaction = connection.BeginTransaction();
                var result = operation(connection, transaction);
                ct.ThrowIfCancellationRequested();
                transaction.Commit();
                return result;
            }, ct).ConfigureAwait(false);
        }
        catch (SqliteException error) when (error.SqliteErrorCode == 19)
        {
            throw new GymException(ErrorCode.Conflict, "DataConflict", error);
        }
        catch (Exception error) when (error is SqliteException or IOException or UnauthorizedAccessException)
        {
            throw new GymException(ErrorCode.StorageFailure, "StorageFailure", error);
        }
        finally
        {
            _access.Release();
        }
    }

    public async Task ResetDemoAsync(CancellationToken ct)
    {
        if (!_demo)
            throw new GymException(ErrorCode.Forbidden, "DemoOnly");
        await _access.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            await Task.Run(() =>
            {
                using var connection = new SqliteConnection(_connectionString);
                connection.Open();
                var tables = connection.Rows(null,
                    "SELECT name FROM sqlite_master WHERE type='table' AND name NOT LIKE 'sqlite_%' AND name <> 'schema_migrations'",
                    row => row.Text(0));
                connection.Run(null, "PRAGMA foreign_keys=OFF");
                using var tx = connection.BeginTransaction();
                foreach (var table in tables)
                {
                    var escaped = table.Replace("\"", "\"\"");
                    connection.Run(tx, $"DELETE FROM \"{escaped}\"");
                }
                _seed?.Invoke(connection, tx);
                if (connection.Rows(tx, "PRAGMA foreign_key_check", row => row.Text(0)).Length != 0)
                    throw new GymException(ErrorCode.StorageFailure, "InvalidSeed");
                ct.ThrowIfCancellationRequested();
                tx.Commit();
            }, ct).ConfigureAwait(false);
        }
        catch (SqliteException error)
        {
            throw new GymException(ErrorCode.StorageFailure, "StorageFailure", error);
        }
        finally { _access.Release(); }
    }

    private void Migrate(SqliteConnection connection)
    {
        var assembly = typeof(SqliteDatabase).Assembly;
        var migrations = assembly.GetManifestResourceNames()
            .Where(name => name.StartsWith("MyGym.Infrastructure.Persistence.Migrations.", StringComparison.Ordinal) &&
                name.EndsWith(".sql", StringComparison.Ordinal)).Order(StringComparer.Ordinal).ToArray();
        var known = migrations.Select(name => name.Split('.')[^2]).ToHashSet(StringComparer.Ordinal);

        connection.Run(null, "PRAGMA journal_mode=WAL");
        connection.Run(null, "CREATE TABLE IF NOT EXISTS schema_migrations(id TEXT PRIMARY KEY, checksum TEXT NOT NULL)");
        var applied = connection.Rows(null, "SELECT id,checksum FROM schema_migrations", r => (Id: r.Text(0), Hash: r.Text(1)))
            .ToDictionary(migration => migration.Id, migration => migration.Hash);
        if (applied.Keys.Any(id => !known.Contains(id)))
            throw new GymException(ErrorCode.StorageFailure, "NewerSchema");

        foreach (var name in migrations)
        {
            var id = name.Split('.')[^2];
            using var resource = assembly.GetManifestResourceStream(name)!;
            using var reader = new StreamReader(resource);
            var sql = reader.ReadToEnd().Replace("\r\n", "\n", StringComparison.Ordinal);
            var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(sql)));
            if (applied.TryGetValue(id, out var recorded))
            {
                if (recorded != hash)
                    throw new GymException(ErrorCode.StorageFailure, "MigrationChecksum");
                continue;
            }
            using var migration = connection.BeginTransaction();
            connection.Run(migration, sql);
            connection.Run(migration, "INSERT INTO schema_migrations VALUES($id,$hash)", ("$id", id), ("$hash", hash));
            migration.Commit();
        }
        if (_seed is not null)
        {
            using var transaction = connection.BeginTransaction();
            _seed(connection, transaction);
            transaction.Commit();
        }
    }
}

internal static class Sql
{
    public static int Run(this SqliteConnection db, SqliteTransaction? tx, string text, params (string, object?)[] args)
    {
        using var command = Create(db, tx, text, args);
        return command.ExecuteNonQuery();
    }

    public static T[] Rows<T>(this SqliteConnection db, SqliteTransaction? tx, string text,
        Func<SqliteDataReader, T> map, params (string, object?)[] args)
    {
        using var command = Create(db, tx, text, args);
        using var reader = command.ExecuteReader();
        var values = new List<T>();
        while (reader.Read())
            values.Add(map(reader));
        return [.. values];
    }

    public static long Count(this SqliteConnection db, SqliteTransaction? tx, string text, params (string, object?)[] args) =>
        db.Rows(tx, text, row => row.GetInt64(0), args).Single();

    private static SqliteCommand Create(SqliteConnection db, SqliteTransaction? tx, string text, (string, object?)[] args)
    {
        var command = db.CreateCommand();
        command.Transaction = tx;
        command.CommandText = text;
        foreach (var (name, value) in args)
            command.Parameters.AddWithValue(name, value switch
            {
                null => DBNull.Value,
                Guid id => id.ToString("D"),
                Enum item => Convert.ToInt32(item),
                DateTimeOffset instant => instant.ToUnixTimeMilliseconds(),
                DateOnly day => day.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture),
                _ => value
            });
        return command;
    }

    public static bool Bool(this SqliteDataReader row, int i) => row.GetBoolean(i);
    public static string Text(this SqliteDataReader row, int i) => row.GetString(i);
    public static string? MaybeText(this SqliteDataReader row, int i) => row.IsDBNull(i) ? null : row.GetString(i);
    public static int Int(this SqliteDataReader row, int i) => row.GetInt32(i);
    public static Guid Id(this SqliteDataReader row, int i) => Guid.Parse(row.GetString(i));
    public static Guid? MaybeId(this SqliteDataReader row, int i) => row.IsDBNull(i) ? null : row.Id(i);
    public static DateTimeOffset Time(this SqliteDataReader row, int i) => DateTimeOffset.FromUnixTimeMilliseconds(row.GetInt64(i));
    public static DateTimeOffset? MaybeTime(this SqliteDataReader row, int i) => row.IsDBNull(i) ? null : row.Time(i);
}
