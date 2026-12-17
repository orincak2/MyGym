using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using MyGym.Core;
using MyGym.Infrastructure.DemoLocal;
using MyGym.Infrastructure.Persistence;

namespace MyGym.Infrastructure.Content;

internal sealed record ContentManifest(int ContentVersion, string SourceCommit, int Total, int Curated,
    Dictionary<string, string> Hashes);
internal sealed record ContentOption(Guid ExerciseId, string[] Components);
internal sealed record MediaReference(string Key, string SourceId, string Attribution, string RightsStatus,
    string? RelativePath, string? Sha256, int Width, int Height);

internal sealed class ContentPack
{
    internal ContentManifest Manifest { get; }
    internal Exercise[] Exercises { get; }
    internal ContentOption[] Options { get; }

    internal ContentPack()
    {
        Manifest = WireJson.Read<ContentManifest>(Load("manifest.json"));
        var validated = Manifest.Hashes.ToDictionary(entry => entry.Key, entry =>
        {
            var value = Load(entry.Key);
            var actual = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
            if (actual != entry.Value)
                throw new GymException(ErrorCode.StorageFailure, "InvalidContent");
            return value;
        });
        Exercises = WireJson.Read<Exercise[]>(validated["exercises.sk.json"]);
        Options = WireJson.Read<ContentOption[]>(validated["execution-options.json"]);
        if (Exercises.Length != Manifest.Total || Exercises.Count(e => e.Curated) != Manifest.Curated ||
            Exercises.DistinctBy(e => e.SourceId).Count() != Exercises.Length ||
            !Options.Select(o => o.ExerciseId).Order().SequenceEqual(Exercises.Select(e => e.Id).Order()) ||
            Exercises.Any(e => string.IsNullOrWhiteSpace(e.Description) || e.Steps.Length is < 4 or > 5 ||
                e.Steps.Any(string.IsNullOrWhiteSpace) ||
                string.IsNullOrWhiteSpace(e.TargetGroup) || e.Focus is not { Length: > 0 } ||
                e.Focus.Any(string.IsNullOrWhiteSpace) || e.Focus.Distinct().Count() != e.Focus.Length))
            throw new GymException(ErrorCode.StorageFailure, "InvalidContent");
    }

    internal static string Load(string filename)
    {
        var assembly = typeof(ContentPack).Assembly;
        using var stream = assembly.GetManifestResourceStream("MyGym.Infrastructure.Content." + filename)
            ?? throw new GymException(ErrorCode.StorageFailure, "InvalidContent");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}
