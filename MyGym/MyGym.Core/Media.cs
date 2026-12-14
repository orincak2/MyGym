namespace MyGym.Core;

public sealed record ExerciseMedia(string LocalFile, string Attribution);

public interface IExerciseMediaService
{
    Task<ExerciseMedia?> ResolveAsync(string mediaKey, CancellationToken ct = default);
}
