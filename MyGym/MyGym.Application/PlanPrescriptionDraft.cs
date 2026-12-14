using MyGym.Core;

namespace MyGym.Application;

/// <summary>Edits one exercise and its optional replacements with the same set editor.
/// A replacement never becomes an additional exercise in the plan.</summary>
public sealed class PlanPrescriptionDraft
{
    private readonly List<PlanItem> rows;

    public PlanPrescriptionDraft(PlanItem original)
    {
        rows = [original with { Alternatives = [] }, .. original.Alternatives.Select(Row)];
    }

    public PlanItem Main => rows[0];
    public IReadOnlyList<PlanItem> Rows => rows.AsReadOnly();
    public bool CanAdd => rows.Count < 3;
    public bool Accepts(Guid optionId) => CanAdd && rows.All(r => r.Option.OptionId != optionId);

    private static PlanItem Row(PlanAlternative alt) =>
        new(Guid.NewGuid(), alt.Option, alt.Targets, [], null);

    public Guid Add(OptionSnapshot option)
    {
        Rules.Require(Accepts(option.OptionId), ErrorCode.Validation, "InvalidAlternatives");
        var row = Row(new(option, []));
        rows.Add(row);
        return row.Id;
    }

    public void Update(PlanItem item)
    {
        var index = rows.FindIndex(r => r.Id == item.Id && r.Option.OptionId == item.Option.OptionId);
        Rules.Require(index >= 0, ErrorCode.Validation, "InvalidPrescription");
        rows[index] = item;
    }

    public void Remove(Guid rowId)
    {
        var index = rows.FindIndex(row => row.Id == rowId);
        Rules.Require(index > 0, ErrorCode.Validation, "InvalidAlternatives");
        rows.RemoveAt(index);
    }

    public PlanItem Build()
    {
        var item = Main with
        {
            Alternatives = rows.Skip(1).Select(row => new PlanAlternative(row.Option, row.Targets)).ToArray()
        };
        Rules.ValidatePlan(new("Rozpis", [new(Guid.NewGuid(), "Deň", [item])]), false);
        return item;
    }
}
