namespace MyGym.Core;

// One row per exercise, regardless of the number of ways to perform it in this gym.
// Guid.Empty is the explicit "Bez vybavenia" choice. No setup means unavailable.
public sealed record CatalogSetup(Availability State, Guid[] EquipmentIds)
{
    public bool Contains(Guid id) => id == Guid.Empty ? EquipmentIds.Length == 0 : EquipmentIds.Contains(id);
}

public sealed record CatalogFilterRow(Guid ExerciseId, bool Cardio, string Group, string[] Focus, CatalogSetup[] Setups)
{
    public static CatalogFilterRow From(Exercise exercise, CatalogSetup[] setups)
    {
        var group = exercise.TargetGroup ?? exercise.Muscle switch
        {
            "Predlaktia" => "Ruky",
            "Lýtka" => "Nohy",
            var muscle => muscle
        };
        return new(exercise.Id, exercise.Scheme == MeasurementScheme.Cardio, group, exercise.Focus ?? [], setups);
    }

    // Availability must belong to the same setup as the chosen equipment.
    public Availability? Match(CatalogSelection selection)
    {
        if (selection.Cardio is bool cardio && cardio != Cardio ||
            selection.Group is not null && selection.Group != Group ||
            selection.Focus is not null && !Focus.Contains(selection.Focus))
            return null;

        Availability? best = selection.EquipmentId is null ? Availability.Missing : null;
        foreach (var setup in Setups)
        {
            if (selection.EquipmentId is Guid id && !setup.Contains(id)) continue;
            if (setup.State == Availability.Available) return Availability.Available;
            if (best is null || setup.State == Availability.Unverified) best = setup.State;
        }
        return selection.AvailableOnly ? null : best;
    }
}

public sealed record CatalogSelection(bool? Cardio = false, string? Group = null, string? Focus = null,
    Guid? EquipmentId = null, bool AvailableOnly = true);

public sealed record CatalogFilterEquipment(Guid Id, string Name, string? ImageKey);
public sealed record CatalogFilterData(CatalogFilterRow[] Rows, CatalogFilterEquipment[] Equipment)
{
    public int Count(CatalogSelection selection) => Rows.Count(row => row.Match(selection).HasValue);

    public CatalogFilterEquipment[] EquipmentFor(CatalogSelection selection)
    {
        var all = selection with { EquipmentId = null };
        var ids = new HashSet<Guid>();
        foreach (var row in Rows.Where(row => row.Match(all).HasValue))
            foreach (var setup in row.Setups)
            {
                if (selection.AvailableOnly && setup.State != Availability.Available) continue;
                if (setup.EquipmentIds.Length == 0) ids.Add(Guid.Empty);
                else ids.UnionWith(setup.EquipmentIds);
            }
        var result = Equipment.Where(e => ids.Contains(e.Id)).ToList();
        if (ids.Contains(Guid.Empty)) result.Add(new(Guid.Empty, "Bez vybavenia", null));
        return result.ToArray();
    }

    public CatalogSelection Reconcile(CatalogSelection selection) =>
        selection.EquipmentId is Guid id && !EquipmentFor(selection).Any(e => e.Id == id)
            ? selection with { EquipmentId = null } : selection;
}
