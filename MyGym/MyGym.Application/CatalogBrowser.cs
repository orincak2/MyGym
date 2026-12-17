using System.Globalization;
using MyGym.Core;

namespace MyGym.Application;

/// <summary>One gym and one account. The same rows drive the sheet, the list and the index.</summary>
public sealed class CatalogBrowser
{
    private static readonly CultureInfo Slovak = CultureInfo.GetCultureInfo("sk-SK");
    private readonly Dictionary<Guid, CatalogItem> items;
    private readonly CatalogFilterData data;

    public CatalogBrowser(CatalogFilterData data, IEnumerable<CatalogItem> catalog, IReadOnlySet<Guid>? excluded = null)
    {
        items = catalog.DistinctBy(item => item.Exercise.Id).ToDictionary(item => item.Exercise.Id);
        this.data = data with
        {
            Rows = data.Rows.Where(row => items.ContainsKey(row.ExerciseId) && excluded?.Contains(row.ExerciseId) != true)
                .OrderBy(row => items[row.ExerciseId].Exercise.Name, StringComparer.Create(Slovak, true))
                .ThenBy(row => row.ExerciseId).ToArray()
        };
    }

    public static async Task<CatalogBrowser> LoadAsync(ICatalogService api, Guid gymId, IReadOnlySet<Guid>? excluded,
        CancellationToken ct)
    {
        var metadata = api.GetCatalogFiltersAsync(gymId, "", false, ct);
        var exercises = ReadPagesAsync(api, new(gymId, Scope: CatalogScope.All), ct);
        await Task.WhenAll(metadata, exercises);
        return new(await metadata, await exercises, excluded);
    }

    // One bounded request at a time. Never issue a detail request per exercise.
    public static async Task<CatalogItem[]> ReadPagesAsync(ICatalogService api, CatalogQuery query, CancellationToken ct)
    {
        const int pageSize = 100;
        var list = new List<CatalogItem>();
        while (true)
        {
            var page = await api.SearchExercisesAsync(query with { Offset = list.Count, Limit = pageSize }, ct);
            list.AddRange(page);
            if (page.Length < pageSize) return list.ToArray();
        }
    }

    public static bool Matches(string name, string search) =>
        // Slovak collation treats č and c as different letters even with IgnoreNonSpace.
        CultureInfo.InvariantCulture.CompareInfo.IndexOf(name, search.Trim(),
            CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace) >= 0;

    public CatalogFilterData Filter(string search, bool favoritesOnly) =>
        string.IsNullOrWhiteSpace(search) && !favoritesOnly ? data : data with
        {
            Rows = data.Rows.Where(row => (!favoritesOnly || items[row.ExerciseId].Favorite) &&
                Matches(items[row.ExerciseId].Exercise.Name, search)).ToArray()
        };

    public void SetFavorite(Guid exerciseId, bool favorite) =>
        items[exerciseId] = items[exerciseId] with { Favorite = favorite };

    public CatalogResult[] Results(CatalogFilterData filtered, CatalogSelection selection, bool descending)
    {
        var result = new List<CatalogResult>();
        foreach (var row in filtered.Rows)
        {
            if (row.Match(selection) is not { } availability) continue;
            var item = items[row.ExerciseId] with { Availability = availability };
            var name = item.Exercise.Name.TrimStart();
            var letter = name.Length == 0 || !char.IsLetter(name[0]) ? "#" :
                name.StartsWith("Ch", StringComparison.OrdinalIgnoreCase) ? "Ch" : name[..1].ToUpper(Slovak);
            letter = letter switch
            {
                "Á" or "Ä" => "A", "É" => "E", "Í" => "I", "Ó" or "Ô" => "O", "Ú" => "U", "Ý" => "Y",
                _ => letter
            };
            var focus = selection.Focus ?? row.Focus.FirstOrDefault();
            var description = string.IsNullOrWhiteSpace(focus) || focus == row.Group ? row.Group : $"{row.Group} · {focus}";
            result.Add(new(item, letter, description));
        }
        // Android can interleave Š with S in a name sort. Each letter must own one contiguous section.
        const string alphabet = "A B C Č D Ď E F G H Ch I J K L Ľ M N Ň O P Q R S Š T Ť U V W X Y Z Ž";
        var grouped = result.GroupBy(r => r.Letter)
            .OrderBy(section => alphabet.IndexOf(section.Key, StringComparison.Ordinal))
            .SelectMany(section => section);
        return (descending ? grouped.Reverse() : grouped).ToArray();
    }

    public static RecentExercise[] Recent(CatalogResult[] matches, IEnumerable<Workout> history)
    {
        var visible = matches.ToDictionary(r => r.Item.Exercise.Id);
        var recent = new List<RecentExercise>();
        foreach (var workout in history.OrderByDescending(w => w.PerformedOn).ThenByDescending(w => w.EndedAt))
        {
            foreach (var set in workout.Sets.Reverse())
            {
                if (!visible.Remove(set.Option.ExerciseId, out var exercise)) continue;
                recent.Add(new(exercise, workout.PerformedOn, set));
                if (recent.Count == 10) return recent.ToArray();
            }
        }
        return recent.ToArray();
    }
}

public sealed record CatalogResult(CatalogItem Item, string Letter, string Description);
public sealed record RecentExercise(CatalogResult Exercise, DateOnly Date, PerformedSet Set);
