using MyGym.Application;
using MyGym.Core;
using Sharpnado.MaterialFrame;

namespace MyGym.Presentation;

public sealed partial class AppFlow
{
    private async Task OpenWorkoutAsync(WorkoutDraft draft)
    {
        await workouts.AuthorizeWorkoutAsync(draft.OwnerId, draft.GymId);
        _draftOwner = draft.OwnerId;
        var selected = draft.Open?.ItemId ?? draft.Items.FirstOrDefault(i => !i.Skipped)?.Id;
        var save = new SemaphoreSlim(1);
        FeaturePage? page = null;
        page = LayoutPage("LiveWorkout", async ct =>
        {
            await workouts.AuthorizeWorkoutAsync(draft.OwnerId, draft.GymId, ct);
            draft = await runtime.ResumeAsync(draft.OwnerId, ct) ?? draft;
            if (draft.Finish is { } frozen) return FinishPanel(frozen);
            var item = draft.Items.FirstOrDefault(i => i.Id == selected) ?? draft.Items.FirstOrDefault(i => !i.Skipped);
            selected = item?.Id;
            if (item is { Skipped: false } && draft.Open is null && (item.Option.GymId is null || item.Option.GymId == draft.GymId))
                draft = await runtime.OpenSetAsync(draft, item.Id, ct);

            var elapsed = Ui.Label("", 18, muted: true);
            var header = WorkoutHeader(draft.Name, "Minimize", CloseWorkoutAsync);
            header.Add(elapsed, 2);
            elapsed.VerticalOptions = LayoutOptions.Center;
            var content = Ui.Stack();
            if (draft.OwnerId != Session.Person.Id)
            {
                var client = (await coaching.GetCoachingAsync(ct)).Single(c => c.Client.Id == draft.OwnerId).Client;
                content.Add(Ui.Label(client.Name, 18, true));
            }
            SetFields? fields = null;
            var timer = Ui.Label("00:00", 58, true); timer.HorizontalTextAlignment = TextAlignment.Center;
            if (item is not null)
            {
                var selector = new Grid { ColumnDefinitions = [new(4), new(GridLength.Star), new(36)], ColumnSpacing = 14 };
                var accent = new BoxView { CornerRadius = 2 }; accent.SetDynamicResource(BoxView.ColorProperty, "Accent"); selector.Add(accent);
                var text = Ui.Stack(Ui.Label(item.Option.Name, 23, true), Ui.Label(OptionName(item.Option), 16, muted: true)); text.Spacing = 2;
                var more = Ui.Stack(); more.IsVisible = false;
                selector.Add(text, 1); selector.Add(UI.IconButton("Down", "Možnosti cviku", () =>
                { more.IsVisible = !more.IsVisible; return Task.CompletedTask; }, color: "Accent"), 2);
                content.Add(Ui.Card(selector, 17));
                var done = draft.Sets.Where(s => s.ItemId == item.Id).OrderBy(s => s.Ordinal).ToArray();
                var chips = new HorizontalStackLayout { Spacing = 8 };
                var total = Math.Max(Math.Max(1, item.Targets.Length), draft.Open?.ItemId == item.Id ? draft.Open.Ordinal : done.Length);
                for (var ordinal = 1; ordinal <= total; ordinal++)
                {
                    var n = ordinal;
                    var recorded = done.FirstOrDefault(s => s.Ordinal == n);
                    var chip = UI.Button($"{(recorded is null ? "" : "✓ ")}{n}. séria", recorded is null
                        ? () => ChangeAsync(() => runtime.OpenSetAsync(draft, item.Id))
                        : () => PushAsync(RecordedSetPage(recorded, input => ChangeAsync(() => runtime.EditSetAsync(draft, recorded.Id, input)),
                            () => ChangeAsync(() => runtime.RemoveSetAsync(draft, recorded.Id)))), draft.Open?.ItemId == item.Id && draft.Open.Ordinal == n);
                    chip.FontSize = 15; chip.WidthRequest = 102; chips.Add(chip);
                }
                content.Add(new ScrollView { Orientation = ScrollOrientation.Horizontal, Content = chips, HorizontalScrollBarVisibility = ScrollBarVisibility.Never });
                if (draft.Open is { } open && open.ItemId == item.Id)
                {
                    fields = SetFields.Create(item.Option, open.Input, UI, draft.Timer.Stopped || draft.Timer.RunningSince is null && draft.Timer.AccumulatedMs == 0, false);
                    if (item.Option.Scheme is MeasurementScheme.Cardio or MeasurementScheme.Duration)
                    {
                        content.Add(Ui.Card(timer, 22));
                        content.Add(Ui.Row(UI.Button(draft.Timer.RunningSince.HasValue ? "Pause" : "Continue", () => TimerAsync(fields, !draft.Timer.RunningSince.HasValue, false), true),
                            UI.OutlineButton("StopTimer", () => TimerAsync(fields, false, true))));
                    }
                    if (draft.Timer.RunningSince is null) content.Add(fields.View);
                    var currentFields = fields;
                    var editStamp = 0;
                    fields.Changed += async (_, _) =>
                    {
                        var stamp = ++editStamp;
                        await Task.Delay(450);
                        if (stamp != editStamp || draft.Open?.Id != open.Id || draft.Finish is not null) return;
                        await UI.GuardAsync(async () =>
                        {
                            try { await ChangeAsync(() => draft.Open?.Id == open.Id ? runtime.UpdateOpenSetAsync(draft, currentFields.Value()) : Task.FromResult(draft), false); }
                            catch (GymException ex) when (ex.Code == ErrorCode.Validation) { }
                        });
                    };
                }
                more.Add(UI.TextButton("ChangeExecution", () => PushAsync(ChangeExecutionPage(item,
                    option => ChangeAsync(() => runtime.ChangeOptionAsync(draft, item.Id, option))))));
                if (fields?.Options is { } options)
                {
                    options.IsVisible = true;
                    more.Add(options);
                }
                more.Add(UI.TextButton("Instructions", () => PushAsync(Page("Instructions", async token =>
                {
                    var detail = await catalog.GetExerciseAsync(draft.GymId, item.Option.ExerciseId, token);
                    return Ui.Stack(Ui.Label(detail.Exercise.Name, 26, true), await ExerciseInstructionsAsync(detail.Exercise, token));
                }))));
                more.Add(UI.TextButton("EquipmentNote", async () =>
                {
                    var note = await workouts.GetExerciseNoteAsync(draft.OwnerId, item.Option.ExerciseId, item.Option.OptionId);
                    var updated = await UI.PromptAsync("EquipmentNote", OptionName(item.Option), note);
                    if (updated is not null) await workouts.SaveExerciseNoteAsync(draft.OwnerId, item.Option.ExerciseId, item.Option.OptionId, updated);
                }));
                more.Add(UI.TextButton(item.Skipped ? "RestoreExercise" : "SkipExercise", () => ChangeAsync(() => runtime.SkipExerciseAsync(draft, item.Id, !item.Skipped))));
                var index = Array.FindIndex(draft.Items, i => i.Id == item.Id);
                if (index > 0) more.Add(UI.TextButton("MoveUp", () => ChangeAsync(() => runtime.MoveExerciseAsync(draft, item.Id, index - 1))));
                if (index + 1 < draft.Items.Length) more.Add(UI.TextButton("MoveDown", () => ChangeAsync(() => runtime.MoveExerciseAsync(draft, item.Id, index + 1))));
                more.Add(UI.TextButton("AddExercise", AddExerciseAsync));
                more.Add(UI.TextButton("WorkoutNote", EditNoteAsync));
                if (draft.Removed is not null) more.Add(UI.TextButton("UndoSet", () => ChangeAsync(() => runtime.UndoRemoveAsync(draft))));
                content.Add(more);
            }
            else content.Add(Ui.Label("EmptyWorkout", muted: true));
            if (item is null) content.Add(UI.Button("AddExercise", AddExerciseAsync, true));
            var scroll = FeaturePage.Scroll(content);
            var actions = Ui.Stack();
            if (fields is not null && draft.Timer.RunningSince is null)
                actions.Add(UI.Button("ConfirmSet", () => ChangeAsync(() => runtime.ConfirmAsync(draft, fields.Value(), Preferences.Default.Get("mygym.rest.seconds", 90))), true));
            actions.Add(Ui.Row(UI.OutlineButton("Ďalší cvik", NextAsync), UI.OutlineButton("FinishWorkout", () => ChangeAsync(() => runtime.FreezeAsync(draft, null)))));
            actions.Margin = new Thickness(20, 4, 20, 14);
            actions.Spacing = 8;

            var remaining = Ui.Label("", 35, true); remaining.HorizontalTextAlignment = TextAlignment.Center;
            remaining.VerticalTextAlignment = TextAlignment.Center;
            var ring = new RestRing(); var dial = new Grid { HorizontalOptions = LayoutOptions.Center };
            dial.Add(ring); dial.Add(remaining);
            var last = draft.Sets.LastOrDefault();
            var lastItem = draft.Items.FirstOrDefault(i => i.Id == last?.ItemId);
            var nextSet = lastItem?.Targets.ElementAtOrDefault(last?.Ordinal ?? 0);
            var nextTitle = Ui.Label(nextSet is null ? "Nasledujúci cvik" : "Nasledujúca séria", 15, muted: true);
            nextTitle.HorizontalTextAlignment = TextAlignment.Center;
            var targetTitle = Ui.Label(nextSet is null ? NextTarget(draft) : $"{last!.Ordinal + 1}. séria", 24, true);
            targetTitle.HorizontalTextAlignment = TextAlignment.Center;
            var targetValues = Ui.Label(nextSet is null || lastItem is null ? "" : TargetLabel(nextSet, lastItem.Option), 17, true);
            targetValues.HorizontalTextAlignment = TextAlignment.Center;
            var center = Ui.Stack(dial, nextTitle, targetTitle, targetValues); center.Spacing = 10;
            center.VerticalOptions = LayoutOptions.Center;
            var restContent = new Grid { RowDefinitions = [new(GridLength.Star), new(GridLength.Auto)], Padding = new Thickness(18, 0, 18, 12), BackgroundColor = Colors.Black.WithAlpha(.72f) };
            restContent.Add(center);
            restContent.Add(UI.Button("Preskočiť pauzu", () => ChangeAsync(() => runtime.AdjustRestAsync(draft, 0)), true), 0, 1);
            UI.Tap(dial, "AdjustRest", async () =>
            {
                var value = await UI.PromptAsync("Rest", "Seconds", "90", Keyboard.Numeric);
                if (value is not null) await ChangeAsync(() => runtime.AdjustRestAsync(draft, ParseInt(value)));
            });
            var rest = new MaterialFrame { Content = restContent, MaterialTheme = MaterialFrame.Theme.AcrylicBlur,
                AndroidBlurRadius = 9, Padding = 0, CornerRadius = 0 };
            rest.SetAppTheme(MaterialFrame.MaterialBlurStyleProperty, MaterialFrame.BlurStyle.Light, MaterialFrame.BlurStyle.Dark);
            var tick = page!.Dispatcher.CreateTimer();
            tick.Interval = TimeSpan.FromSeconds(1);
            tick.Tick += (_, _) => UpdateClock();
            scroll.Loaded += (_, _) => { UpdateClock(); tick.Start(); };
            scroll.Unloaded += (_, _) => tick.Stop();
            UpdateClock();
            return new FeatureContent(scroll, Header: header, Footer: actions, Overlay: rest);

            void UpdateClock()
            {
                elapsed.Text = draft.StartedAt is { } start ? Duration((Now - start).TotalMilliseconds) : Texts.Get("Backdated");
                var milliseconds = runtime.RestRemainingMilliseconds(draft);
                var resting = milliseconds > 0;
                rest.IsVisible = resting;
                if (scroll.InputTransparent != resting)
                {
                    scroll.InputTransparent = resting;
                    actions.InputTransparent = resting;
                    header.InputTransparent = resting;
                    AutomationProperties.SetExcludedWithChildren(scroll, resting);
                    AutomationProperties.SetExcludedWithChildren(header, resting);
                    AutomationProperties.SetExcludedWithChildren(actions, resting);
                }
                remaining.Text = Duration(milliseconds);
                ring.Progress = milliseconds / Math.Max(1, draft.RestDurationMs ?? Preferences.Default.Get("mygym.rest.seconds", 90) * 1000d); ring.Invalidate();
                try { timer.Text = Duration(runtime.IntervalMilliseconds(draft)); }
                catch (GymException error) { timer.Text = Texts.Error(error); }
            }
        });
        await WorkoutModalAsync(page);

        Task AddExerciseAsync() => PushAsync(ExercisePicker("AddExercise", async option =>
        {
            await BackAsync(); await BackAsync();
            await ChangeAsync(async () => { var next = await runtime.AddExerciseAsync(draft, option); selected = next.Items.Last().Id; return next; });
        }, true, draft.Items.Select(item => item.Option.ExerciseId).ToHashSet()));

        async Task EditNoteAsync()
        {
            var note = await UI.PromptAsync("WorkoutNote", "WorkoutNote", draft.Note);
            if (note is not null) await ChangeAsync(() => runtime.SetNoteAsync(draft, note));
        }

        async Task NextAsync()
        {
            Rules.Require(draft.Timer.RunningSince is null, ErrorCode.Validation, "StopExerciseTimer");
            if (draft.Items.Length == 0) return;
            var current = Array.FindIndex(draft.Items, i => i.Id == selected);
            var next = draft.Items.Skip(current + 1).Concat(draft.Items.Take(current + 1)).FirstOrDefault(i => !i.Skipped);
            if (next is null) return;
            selected = next.Id;
            await ChangeAsync(() => runtime.OpenSetAsync(draft, next.Id));
        }

        async Task TimerAsync(SetFields fields, bool start, bool stop) => await ChangeAsync(async () =>
        {
            draft = await runtime.UpdateOpenSetAsync(draft, fields.Value());
            return start ? await runtime.RunIntervalAsync(draft) : await runtime.PauseOrStopIntervalAsync(draft, stop);
        });

        async Task ChangeAsync(Func<Task<WorkoutDraft>> change, bool reload = true)
        {
            await save.WaitAsync();
            try { draft = await change(); if (reload) await page!.ReloadAsync(); }
            finally { save.Release(); }
        }

        FeatureContent FinishPanel(FinishIntent intent)
        {
            var note = Ui.Editor("Pridať poznámku…", draft.Note); note.IsReadOnly = intent.Submitted;
            var heading = WorkoutHeader("WorkoutSummary", intent.Submitted ? "Minimize" : "ContinueWorkout",
                intent.Submitted ? CloseWorkoutAsync : ContinueSummaryAsync);
            var workoutIdentity = Ui.Stack(Ui.Label(draft.Name, 22, true), Ui.Label(draft.GymName, 15, muted: true)); workoutIdentity.Spacing = 3;
            var stack = Ui.Stack(workoutIdentity);
            var duration = draft.StartedAt is { } start ? Duration((intent.FrozenEnd - start).TotalMilliseconds) : Texts.Get("UnknownDuration");
            var statistics = new Grid { ColumnDefinitions = [new(GridLength.Star), new(1), new(GridLength.Star), new(1), new(GridLength.Star)], ColumnSpacing = 12 };
            statistics.Add(Stat(duration, "Trvanie")); statistics.Add(Ui.Divider(true), 1);
            statistics.Add(Stat(draft.Sets.Select(s => s.ItemId).Distinct().Count().ToString(), "Cviky"), 2); statistics.Add(Ui.Divider(true), 3);
            statistics.Add(Stat(draft.Sets.Length.ToString(), "Série"), 4); stack.Add(Ui.Card(statistics));
            var exercises = Ui.Stack(); exercises.Spacing = 12;
            foreach (var group in draft.Sets.GroupBy(s => s.Option))
            {
                if (exercises.Children.Count > 0) exercises.Add(Ui.Divider());
                var row = new Grid { ColumnDefinitions = [new(3), new(GridLength.Star), new(22)], ColumnSpacing = 12 };
                var stripe = new BoxView { CornerRadius = 2 }; stripe.SetDynamicResource(BoxView.ColorProperty, "Accent"); row.Add(stripe);
                var labels = Ui.Stack(Ui.Label(group.Key.Name, 18, true), Ui.Label($"{OptionName(group.Key)} · {group.Count()} série", 14, muted: true)); labels.Spacing = 3;
                row.Add(labels, 1); row.Add(Ui.Icon("Next", 18, "Accent"), 2);
                exercises.Add(UI.Tap(row, group.Key.Name, () => PushAsync(StaticPage(group.Key.Name, () =>
                    Ui.Stack(Ui.Label(group.Key.Name, 24, true), Ui.Label(OptionName(group.Key), muted: true), Ui.Card(SetTable(group)))))));
            }
            if (exercises.Children.Count > 0) stack.Add(Ui.Card(exercises));
            stack.Add(Ui.Label("Poznámka", 17, true)); stack.Add(Ui.Card(note, 8));
            if (intent.Workout is null) stack.Add(Ui.Label("NoCompletedSets", muted: true));
            var actions = Ui.Stack(UI.Button(intent.Submitted ? "CheckSave" : "SaveWorkout", async () =>
            {
                if (!await save.WaitAsync(0)) return;
                try
                {
                    if (!intent.Submitted && note.Text != draft.Note) draft = await runtime.SetSummaryNoteAsync(draft, note.Text);
                    await runtime.FinishAsync(draft, intent.TargetGymId);
                    _draftOwner = null;
                    await CloseWorkoutAsync();
                    if (intent.TargetGymId.HasValue) await BootstrapAsync();
                }
                catch { await page!.ReloadAsync(); throw; }
                finally { save.Release(); }
                if (intent.Workout is not null) await ShowAwardsAsync(draft);
            }, true));
            if (!intent.Submitted) actions.Add(UI.OutlineButton("ContinueWorkout", ContinueSummaryAsync));
            actions.Spacing = 8;
            actions.Margin = new Thickness(20, 4, 20, 14);
            return new FeatureContent(FeaturePage.Scroll(stack), Header: heading, Footer: actions);
            Task ContinueSummaryAsync() => ChangeAsync(async () =>
            {
                if (note.Text != draft.Note) draft = await runtime.SetSummaryNoteAsync(draft, note.Text);
                return await runtime.ContinueAsync(draft);
            });
            View Stat(string value, string label)
            {
                var number = Ui.Label(value, 23, true); number.HorizontalTextAlignment = TextAlignment.Center;
                var caption = Ui.Label(label, 13, muted: true); caption.HorizontalTextAlignment = TextAlignment.Center;
                var panel = Ui.Stack(number, caption); panel.Spacing = 3; return panel;
            }
        }
    }

    private Grid WorkoutHeader(string title, string backLabel, Func<Task> back)
    {
        var header = new Grid
        {
            ColumnDefinitions = [new(44), new(GridLength.Star), new(GridLength.Auto)],
            ColumnSpacing = 10, Padding = new Thickness(16, 8, 20, 4)
        };
        header.Add(UI.BackButton(backLabel, back));
        var name = Ui.Label(title, 23, true);
        name.VerticalOptions = LayoutOptions.Center;
        SemanticProperties.SetHeadingLevel(name, SemanticHeadingLevel.Level1);
        header.Add(name, 1);
        return header;
    }

    private View SetTable(IEnumerable<PerformedSet> sets, Func<PerformedSet, Task>? edit = null)
    {
        var rows = Ui.Stack(); rows.Spacing = 8;
        var values = sets.ToArray();
        var option = values.FirstOrDefault()?.Option;
        if (option is null) return rows;
        var cardio = option.Scheme is MeasurementScheme.Cardio or MeasurementScheme.Duration;
        rows.Add(Ui.Row(Ui.Label("Séria", 13, true), Ui.Label(cardio ? "Čas" : option.Scheme == MeasurementScheme.Assisted ? "Dopomoc (kg)" : option.Unit == LoadUnit.Level ? "Úroveň" : "Váha (kg)", 13, true), Ui.Label(cardio ? "Vzdialenosť (km)" : "Opakovania", 13, true)));
        rows.Add(Ui.Divider());
        foreach (var set in values)
        {
            var v = set.Input.Values;
            var value = cardio ? v.DurationMs.HasValue ? Duration(v.DurationMs.Value) : "–" :
                Number(option.Scheme == MeasurementScheme.Assisted ? v.AssistanceGrams / 1000m : option.Unit == LoadUnit.Level ? v.Load : v.Load / 1000m);
            var other = cardio ? Number(v.DistanceMeters / 1000m) : v.Reps?.ToString() ?? "–";
            var row = Ui.Row(Ui.Label(set.Ordinal.ToString(), 17, true), Ui.Label(value, 17, true), Ui.Label(other, 17, true)); row.MinimumHeightRequest = 44;
            rows.Add(edit is null ? row : UI.Tap(row, SetLabel(set), () => edit(set)));
            if (set.Input.Kind != SetKind.Work || set.Input.RpeHalfPoints.HasValue) rows.Add(Ui.Label(SetLabel(set), 13, muted: true));
            if (!string.IsNullOrWhiteSpace(set.Input.Note)) rows.Add(Ui.Label(set.Input.Note, 14, muted: true));
            rows.Add(Ui.Divider());
        }
        return rows;
    }
}
