using System.Security.Cryptography;
using MyGym.Core;

namespace MyGym.Infrastructure.Content;

public sealed class ExerciseMediaService(string cachePath, Func<string, Task<Stream>> openAsset) : IExerciseMediaService
{
    private const int MaximumFiles = 12;
    private const long MaximumFileBytes = 4 * 1024 * 1024;
    private readonly SemaphoreSlim _access = new(1);
    private readonly Lazy<Dictionary<string, MediaReference>> _manifest = new(() =>
        WireJson.Read<MediaReference[]>(ContentPack.Load("media-manifest.json")).ToDictionary(entry => entry.Key));

    public async Task<ExerciseMedia?> ResolveAsync(string mediaKey, CancellationToken ct = default)
    {
        if (!_manifest.Value.TryGetValue(mediaKey, out var media) ||
            media is not { RightsStatus: "licensed-for-app", RelativePath: { } asset, Sha256: { Length: 64 } hash } ||
            !hash.All(Uri.IsHexDigit) || !asset.StartsWith("exercise-media/", StringComparison.Ordinal) ||
            asset.Contains("..", StringComparison.Ordinal) || !asset.EndsWith(".gif", StringComparison.OrdinalIgnoreCase))
            return null;

        await _access.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            Directory.CreateDirectory(cachePath);
            var path = Path.Combine(cachePath, hash.ToLowerInvariant() + ".gif");
            if (File.Exists(path))
            {
                await using var existing = File.OpenRead(path);
                if (existing.Length <= MaximumFileBytes && string.Equals(
                    Convert.ToHexString(await SHA256.HashDataAsync(existing, ct)), hash, StringComparison.OrdinalIgnoreCase))
                {
                    File.SetLastWriteTimeUtc(path, DateTime.UtcNow);
                    return new(path, media.Attribution);
                }
            }

            await using var input = await openAsset(asset).ConfigureAwait(false);
            await using var bytes = new MemoryStream();
            var buffer = new byte[16_384];
            int count;
            while ((count = await input.ReadAsync(buffer, ct).ConfigureAwait(false)) > 0)
            {
                if (bytes.Length + count > MaximumFileBytes) return null;
                bytes.Write(buffer, 0, count);
            }
            var content = bytes.ToArray();
            if (!string.Equals(Convert.ToHexString(SHA256.HashData(content)), hash, StringComparison.OrdinalIgnoreCase))
                return null;
            var temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                await File.WriteAllBytesAsync(temporary, content, ct).ConfigureAwait(false);
                File.Move(temporary, path, overwrite: true);
            }
            finally
            {
                if (File.Exists(temporary)) File.Delete(temporary);
            }
            foreach (var stale in new DirectoryInfo(cachePath).GetFiles("*.gif")
                .OrderByDescending(file => file.LastWriteTimeUtc).Skip(MaximumFiles))
                stale.Delete();
            return new(path, media.Attribution);
        }
        catch (IOException) { return null; }
        catch (UnauthorizedAccessException) { return null; }
        finally { _access.Release(); }
    }
}
