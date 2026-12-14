namespace MyGym.Core;

public enum TrainingFrequency { NoHistory, Inactive, Occasional, Regular }
public enum TrophyGrade { Bronze, Silver, Gold, Platinum }
public sealed record MuscleActivity(string Group, int Exercises, int Sets, int ActiveWeeks,
    DateOnly? LastSession, TrainingFrequency Frequency, string[] ExerciseNames, int Skipped = 0);
public sealed record Trophy(string Id, TrophyGrade Grade, string Title, string Description, decimal Value,
    int Target, string Unit, DateOnly? EarnedOn, Guid? WorkoutId, decimal? CommunityPercent = null);
public sealed record ProfileProgress(DateOnly Today, int Sessions, MuscleActivity[] Muscles, Trophy[] Trophies);
