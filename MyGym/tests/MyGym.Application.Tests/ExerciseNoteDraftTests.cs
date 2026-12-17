using MyGym.Application;
using MyGym.Core;

namespace MyGym.Application.Tests;

public sealed class ExerciseNoteDraftTests
{
    private static ExerciseNoteDraft Note(string? text = null) => new(text, MeasurementScheme.ExternalLoad);

    [Theory]
    [InlineData(MeasurementScheme.ExternalLoad, "Sedadlo,Opierka,Rúčky,Úchop,Výška,Sklon,Doraz")]
    [InlineData(MeasurementScheme.Cardio, "Sklon,Rýchlosť,Odpor,Sedadlo,Riadidlá,Tempo")]
    public void EveryMachineSettingCanBeSteppedReopenedAndCleared(MeasurementScheme scheme, string expected)
    {
        const string custom = "Vlastná poznámka.";
        var draft = new ExerciseNoteDraft(custom, scheme);
        Assert.Equal(expected.Split(','), draft.Shortcuts);
        foreach (var name in draft.Shortcuts)
            Assert.True(draft.TryStep(name, 1));

        var reopened = new ExerciseNoteDraft(draft.Text, scheme);
        foreach (var name in reopened.Shortcuts)
        {
            Assert.Equal("1", reopened.Value(name));
            Assert.True(reopened.TryStep(name, -1));
            Assert.Empty(reopened.Value(name));
        }
        Assert.Equal(custom, reopened.Text);
    }

    [Fact]
    public void HeightAndInclineAreIndependentOfExistingPositionsAndGrip()
    {
        var draft = Note("Sedadlo 4, opierka 2, úchop úzky.\nPomaly dole.");
        Assert.True(draft.TryStep("Výška", 1));
        Assert.True(draft.TryStep("Sklon", 1));
        Assert.True(draft.TryStep("Sklon", 1));
        Assert.True(draft.TryStep("Výška", -1));
        Assert.Equal("Sedadlo 4, opierka 2, úchop úzky, sklon 2.\nPomaly dole.", draft.Text);
    }

    [Fact]
    public void SteppingFromAndBackToEmptyPreservesThePersonalText()
    {
        var note = Note("Pomaly dole.");
        Assert.False(note.CanStep("Opierka", -1));
        Assert.True(note.TryStep("Sedadlo", 1));
        Assert.True(note.TryStep("Opierka", 1));
        Assert.True(note.TryStep("Opierka", 1));
        Assert.Equal("Sedadlo 1, opierka 2.\nPomaly dole.", note.Text);
        Assert.True(note.TryStep("Sedadlo", -1));
        Assert.Equal("Opierka 2.\nPomaly dole.", note.Text);
        Assert.False(note.TryStep("Sedadlo", -1));
    }

    [Fact]
    public void SteppingDoesNotOverwriteOlderTextSettingsOrTruncateNotes()
    {
        var note = Note("Rúčky dolu, sedadlo 9, úchop úzky.");
        Assert.False(note.TryStep("Rúčky", 1));
        Assert.False(note.TryStep("Sedadlo", 1, note.Text.Length));
        Assert.Equal("Rúčky dolu, sedadlo 9, úchop úzky.", note.Text);
        Assert.True(note.TryStep("Sedadlo", 1));
        Assert.Equal("Rúčky dolu, sedadlo 10, úchop úzky.", note.Text);
        var cardio = new ExerciseNoteDraft("Rýchlosť 6,5.", MeasurementScheme.Cardio);
        Assert.True(cardio.TryStep("Rýchlosť", 1));
        Assert.Equal("Rýchlosť 7,5.", cardio.Text);
    }

    [Fact]
    public void EmptyShortcutNeverAddsText()
    {
        var note = Note("Pomaly dole.\nNa vrchu nezamknúť kolená.");
        Assert.True(note.TrySet("Sedadlo", "   "));
        Assert.Equal("Pomaly dole.\nNa vrchu nezamknúť kolená.", note.Text);
        Assert.Equal("", Note().Text);
    }

    [Fact]
    public void CombinesValuesAndReopensWithoutDuplicatingTheLabel()
    {
        var note = Note();
        note.TrySet("Sedadlo", "4");
        note.TrySet("Opierka", "2");
        Assert.Equal("Sedadlo 4, opierka 2.", note.Text);
        var reopened = Note(note.Text);
        Assert.Equal("4", reopened.Value("Sedadlo"));
        reopened.TrySet("Sedadlo", "5");
        Assert.Equal("Sedadlo 5, opierka 2.", reopened.Text);
    }

    [Fact]
    public void RemovingFieldsPreservesFreeTextAndCapitalizesTheFirstLabel()
    {
        var note = Note("Podrž dve sekundy.\nDýchaj plynulo.");
        note.TrySet("Sedadlo", "4");
        note.TrySet("Úchop", " úzky ");
        var reopened = Note(note.Text);
        reopened.TrySet("Sedadlo", "");
        Assert.Equal("Úchop úzky.\nPodrž dve sekundy.\nDýchaj plynulo.", reopened.Text);
        reopened.TrySet("Úchop", null);
        Assert.Equal("Podrž dve sekundy.\nDýchaj plynulo.", reopened.Text);
    }

    [Fact]
    public void ManualLineIsNeverPartiallyReinterpreted()
    {
        const string custom = "Sedadlo 4, počas série stále rovný chrbát.";
        var note = Note(custom);
        note.TrySet("Opierka", "hore");
        Assert.Equal("Opierka hore.\n" + custom, note.Text);
    }

    [Fact]
    public void CardioAcceptsDecimalsAndWords()
    {
        var note = new ExerciseNoteDraft("", MeasurementScheme.Cardio);
        note.TrySet("Rýchlosť", "6,5");
        note.TrySet("Tempo", "ľahký beh");
        var reopened = new ExerciseNoteDraft(note.Text, MeasurementScheme.Cardio);
        Assert.Equal("6,5", reopened.Value("Rýchlosť"));
        Assert.Equal("ľahký beh", reopened.Value("Tempo"));
        Assert.Equal("Rýchlosť 6,5, tempo ľahký beh.", reopened.Text);
    }

    [Fact]
    public void ExceedingThePlanLimitCannotTruncateEitherPart()
    {
        var note = Note(new string('a', 389));
        Assert.True(note.TrySet("Sedadlo", "4", 400));
        Assert.Equal(400, note.Text.Length);
        Assert.False(note.TrySet("Opierka", "2", 400));
        Assert.Equal("Sedadlo 4.\n" + new string('a', 389), note.Text);
        Assert.Equal("", note.Value("Opierka"));
    }
}
