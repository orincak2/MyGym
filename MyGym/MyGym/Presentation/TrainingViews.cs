using MyGym.Application;
using MyGym.Core;

namespace MyGym.Presentation;

public sealed partial class AppFlow
{
    private bool? _assignedTab;

    private FeatureContent TrainingView(Guid owner, PlanOverview overview)
    {
        var gym = Gym;
        var assigned = _assignedTab ?? overview.HasActiveAssignments;
        var latest = overview.LastWorkouts.ToDictionary(item => item.PlanId, item => item.PerformedOn);

        Task CreatePlanAsync() => PushAsync(PlanEditPage(owner, null));
        var header = new Grid
        {
            ColumnDefinitions = [new(GridLength.Star), new(GridLength.Auto)],
            ColumnSpacing = 8,
            MinimumHeightRequest = 56,
            Margin = new Thickness(20, 12, 20, 0)
        };
        var title = Ui.Label("Training", 32, true);
        title.VerticalOptions = LayoutOptions.Center;
        SemanticProperties.SetHeadingLevel(title, SemanticHeadingLevel.Level1);
        header.Add(title);
        var add = UI.AddButton("CreatePlan", CreatePlanAsync);
        add.IsVisible = !assigned;
        header.Add(add, 1);
        var personalPlans = BuildPlans(fromCoach: false);
        var coachPlans = BuildPlans(fromCoach: true);
        var content = new ContentView { Content = assigned ? coachPlans : personalPlans };
        var stack = Ui.Stack(UI.PillSegments("MyPlans", "FromCoach", assigned, SelectSegment, accentSelection: true), content);
        stack.Spacing = 12;
        return new FeatureContent(FeaturePage.Scroll(stack), Header: header, ReuseScrollView: true, ScrollBehindHeader: true);

        View BuildPlans(bool fromCoach)
        {
            var entries = fromCoach
                ? overview.Plans.Assigned.Select(item => (item.Plan, Assignment: (Guid?)item.Id)).ToArray()
                : overview.Plans.Own.Select(plan => (Plan: plan, Assignment: (Guid?)null)).ToArray();
            var recommendation = entries.FirstOrDefault(entry => fromCoach
                ? entry.Assignment == overview.RecommendedAssignmentId
                : entry.Plan.Id == overview.RecommendedOwnPlanId);
            var section = new VerticalStackLayout { Spacing = 12 };
            if (recommendation.Plan is { } recommended && PlanRotation.DayForGym(recommended, gym.Id) is { } day)
            {
                section.Add(WorkoutPhotoCard("TodayPlan", recommended.Document.Name, PreviewExercises(day), "OpenPlan",
                    () => OpenPlanAsync(recommended, recommendation.Assignment), LastWorkout(recommended.Id)));
            }
            else
                section.Add(Ui.Card(Ui.Label(entries.Length == 0
                    ? (fromCoach ? "NoAssignedPlans" : "NoPlans") : "ChooseWorkoutPlan", 18, true), outlined: false));

            foreach (var group in entries.Where(item => item.Plan.Id != recommendation.Plan?.Id).Chunk(2))
            {
                var row = new Grid { ColumnDefinitions = [new(GridLength.Star), new(GridLength.Star)], ColumnSpacing = 10 };
                for (var index = 0; index < group.Length; index++)
                {
                    var item = group[index];
                    row.Add(PlanCard(item.Plan, LastWorkout(item.Plan.Id), () => OpenPlanAsync(item.Plan, item.Assignment)), index);
                }
                section.Add(row);
            }

            if (!fromCoach)
            {
                var create = UI.OutlineButton("+  " + Texts.Get("CreatePlan"), CreatePlanAsync);
                SemanticProperties.SetDescription(create, Texts.Get("CreatePlan"));
                section.Add(create);
                var start = UI.Button("StartWithoutPlan", () => StartWorkoutAsync(owner, Texts.Get("Training")));
                start.BorderWidth = 0;
                start.ClearValue(VisualElement.BackgroundColorProperty);
                start.SetDynamicResource(VisualElement.BackgroundColorProperty, "Raised");
                start.SetDynamicResource(Button.TextColorProperty, "Accent");
                section.Add(start);
            }
            var history = Ui.Label("WorkoutHistory", 13);
            history.SetDynamicResource(Label.TextColorProperty, "Accent");
            history.HorizontalTextAlignment = TextAlignment.Center;
            history.VerticalTextAlignment = TextAlignment.Start;
            section.Add(UI.Tap(history, "WorkoutHistory", () => PushAsync(HistoryPage(owner, readOnly: fromCoach))));
            return section;

            Task OpenPlanAsync(Plan plan, Guid? assignment) =>
                PushAsync(PlanPage(owner, plan.Id, assignment, allowPersonalCopy: !fromCoach));
        }

        Task SelectSegment(bool fromCoach)
        {
            _assignedTab = fromCoach;
            add.IsVisible = !fromCoach;
            content.Content = fromCoach ? coachPlans : personalPlans;
            return Task.CompletedTask;
        }

        string LastWorkout(Guid planId)
        {
            if (!latest.TryGetValue(planId, out var date))
                return Texts.Get("NoPlanWorkout");
            var sameYear = date.Year == Rules.LocalDate(Now, gym.TimeZoneId).Year;
            return string.Format(Texts.Slovak, Texts.Get("LastPlanWorkout"),
                date.ToString(sameYear ? "d. M." : "d. M. yyyy", Texts.Slovak));
        }

    }

    private View PlanCard(Plan plan, string lastWorkout, Func<Task> open)
    {
        var count = plan.Document.Days.Sum(day => day.Items.Length);
        var grid = new Grid { HeightRequest = 152 };
        var art = plan.Document.Name.Contains("Nohy", StringComparison.OrdinalIgnoreCase) ? "kettlebell" :
            plan.Document.Name.Contains("Celé telo", StringComparison.OrdinalIgnoreCase) ? "plate" : "dumbbell";
        grid.Add(new ReferenceArtView(art));
        var shade = new BoxView();
        grid.Add(shade);
        grid.PropertyChanged += (_, change) =>
        {
            if (change.PropertyName == nameof(VisualElement.BackgroundColor))
                RefreshShade();
        };
        grid.SetDynamicResource(VisualElement.BackgroundColorProperty, "Surface");
        RefreshShade();

        var name = Ui.Label(plan.Document.Name, 18, true);
        name.MaxLines = 2;
        name.LineBreakMode = LineBreakMode.TailTruncation;
        var exerciseCount = WorkoutCount(count, "ExerciseCountOne", "ExerciseCountFew", "ExercisesCount");
        var text = Ui.Stack(name, Ui.Label(exerciseCount, 13, muted: true));
        text.Spacing = 2;
        var title = new Grid { ColumnDefinitions = [new(3), new(GridLength.Star)], ColumnSpacing = 8,
            Margin = new Thickness(12, 12, 12, 0), VerticalOptions = LayoutOptions.Start };
        var accent = new BoxView { CornerRadius = 2, HeightRequest = 30, VerticalOptions = LayoutOptions.Start };
        accent.SetDynamicResource(BoxView.ColorProperty, "Accent"); title.Add(accent); title.Add(text, 1); grid.Add(title);
        var bottom = new Grid { ColumnDefinitions = [new(GridLength.Star), new(GridLength.Auto)],
            ColumnSpacing = 6, Margin = new Thickness(12, 0, 12, 10), VerticalOptions = LayoutOptions.End };
        var date = Ui.Label(lastWorkout, 12);
        date.VerticalOptions = LayoutOptions.Center;
        bottom.Add(date);
        bottom.Add(Ui.Icon("Next", 16), 1);
        grid.Add(bottom);

        var card = Ui.Card(grid, 0, outlined: false);
        card.SizeChanged += (_, _) =>
        {
            if (card.Width > 0 && Math.Abs(grid.HeightRequest - card.Width + card.StrokeThickness * 2) > .5)
                grid.HeightRequest = card.Width - card.StrokeThickness * 2;
        };
        UI.Tap(grid, $"{plan.Document.Name}, {exerciseCount}, {date.Text}", open, card);
        return card;

        void RefreshShade()
        {
            var surface = grid.BackgroundColor ?? Color.FromArgb("#1E1E1E");
            shade.Background = new LinearGradientBrush(new GradientStopCollection
            {
                new(surface, 0), new(surface.WithAlpha(.94f), .22f), new(surface.WithAlpha(.08f), .61f),
                new(surface.WithAlpha(.16f), .77f), new(surface.WithAlpha(.91f), 1)
            }, new Point(0, 0), new Point(0, 1));
        }
    }

    private FeaturePage PlanPage(Guid owner, Guid planId, Guid? assignmentId = null, bool allowPersonalCopy = true)
    {
        // Keep choices when returning from exercise info, but only for this open plan.
        var alternatives = new Dictionary<Guid, Guid>();
        return LayoutPage("PlanDetail", ct => PlanDetailAsync(owner, planId, assignmentId, allowPersonalCopy, alternatives, ct));
    }

    private async Task<FeatureContent> PlanDetailAsync(Guid owner, Guid planId, Guid? assignmentId,
        bool allowPersonalCopy, Dictionary<Guid, Guid> alternatives, CancellationToken ct)
    {
        var list = await plans.GetPlansAsync(owner, ct);
        var assignment = assignmentId.HasValue ? list.Assigned.SingleOrDefault(a => a.Id == assignmentId) : null;
        var plan = assignment?.Plan ?? list.Own.SingleOrDefault(p => p.Id == planId) ??
            throw new GymException(ErrorCode.NotFound, "PlanNotFound");
        var days = plan.Document.Days;
        var exerciseCount = WorkoutCount(days.Sum(day => day.Items.Length),
            "ExerciseCountOne", "ExerciseCountFew", "ExercisesCount");
        var stack = Ui.Stack();
        Button? edit = null;
        if (_client is not null && owner == _client.Id) stack.Add(Ui.Label(_client.Name, 18, true));
        foreach (var day in days)
        {
            if (days.Length > 1) stack.Add(Ui.Label(day.Name, 20, true));
            foreach (var (index, item) in day.Items.Index())
                stack.Add(PlanExerciseCard(item, index + 1, alternatives));
        }
        if (assignment is null)
        {
            edit = UI.TextButton("Upraviť", () => PushAsync(PlanEditPage(owner, plan, Foreground())), "Accent");
        }
        else if (allowPersonalCopy && owner == Session.Person.Id)
        {
            stack.Add(UI.OutlineButton("PersonalCopy", async () =>
            {
                var copy = await plans.CopyAssignedPlanAsync(assignment.Id);
                await PushAsync(PlanPage(owner, copy.Id));
            }));
        }
        var start = UI.Button("StartWorkout", StartPlanAsync, primary: true);
        start.Margin = new Thickness(20, 4, 20, 14);
        return new FeatureContent(FeaturePage.Scroll(stack), Footer: start,
            HeaderAction: edit, Title: plan.Document.Name, ScrollBehindHeader: true,
            HeaderSubtitle: exerciseCount, ScrollBehindFooter: true);

        async Task StartPlanAsync()
        {
            if (days is [var onlyDay])
            {
                await StartWorkoutAsync(owner, plan.Document.Name, plan, onlyDay.Id, alternatives: alternatives);
                return;
            }
            if (Foreground() is not { } page) return;
            var choices = days.Select((day, index) => $"{index + 1}. {day.Name}").ToArray();
            var selection = await page.DisplayActionSheetAsync("Vyber deň tréningu", Texts.Get("Cancel"), null, choices);
            var selectedDay = Array.IndexOf(choices, selection);
            if (selectedDay >= 0 && Foreground() == page)
                await StartWorkoutAsync(owner, plan.Document.Name, plan, days[selectedDay].Id, alternatives: alternatives);
        }
    }

    private FeaturePage PlanItemPage(PlanItem item) => Page("PlanDetail", async ct =>
    {
        var detail = await catalog.GetExerciseAsync(Gym.Id, item.Option.ExerciseId, ct);
        var prescription = Ui.Stack(Ui.Label(OptionName(item.Option), 18, true));
        if (!string.IsNullOrWhiteSpace(item.Note)) prescription.Add(Ui.Label(item.Note, 14, muted: true));
        foreach (var (index, target) in item.Targets.Index())
        {
            var type = target.Kind == SetKind.Work ? "" : Texts.Get(target.Kind.ToString()) + " · ";
            var effort = target.RpeHalfPoints is int score ? " · RPE " + Number(score / 2m) : "";
            prescription.Add(Ui.Label($"{index+1}. {type}{TargetLabel(target, item.Option)}{effort}"));
            if (!string.IsNullOrWhiteSpace(target.Note)) prescription.Add(Ui.Label(target.Note, 14, muted: true));
        }
        var stack = Ui.Stack(Ui.Label(item.Option.Name, 28, true), await ExerciseInstructionsAsync(detail.Exercise, ct), Ui.Card(prescription));
        if (item.Alternatives.Length > 0) stack.Add(Ui.Label("Alternatives", 19, true));
        foreach (var alternative in item.Alternatives)
            stack.Add(Ui.Card(Ui.Stack(Ui.Label(alternative.Option.Name, 18, true), Ui.Label(OptionName(alternative.Option)),
                Ui.Label(string.Join("\n", alternative.Targets.Select(t => TargetLabel(t, alternative.Option))), muted: true))));
        return stack;
    });

    private FeaturePage PlanEditPage(Guid owner, Plan? plan, Page? detailPage = null) =>
        new PlanEditor(this, plans, workouts, owner, plan, detailPage).Open();

    private static (View Layout, Func<SetTarget> Read) TargetEditor(OptionSnapshot option, SetTarget target)
    {
        var kind = Ui.Picker("SetType", Enum.GetValues<SetKind>(), v => Texts.Get(v.ToString()), (int)target.Kind);
        var side = Ui.Picker("Side", Enum.GetValues<Side>(), v => Texts.Get(v.ToString()), (int)target.Side);
        var reps = Field("Reps", target.Reps);
        var load = Field(option.Unit == LoadUnit.Level ? "UnitLevel" : "Weight", target.Load);
        var assistance = Field("Assistance", target.Assistance);
        var duration = Field("Seconds", target.Seconds);
        var distance = Field("Kilometers", target.Kilometers);
        var rest = Ui.Entry("RestSeconds", target.RestSeconds?.ToString(Texts.Slovak), Keyboard.Numeric);
        var intermediate = Ui.Entry("IntermediateRest", target.IntermediateRestSeconds?.ToString(Texts.Slovak), Keyboard.Numeric);
        var main = new List<View>();
        if (option.Scheme is MeasurementScheme.ExternalLoad or MeasurementScheme.Bodyweight) main.Add(load.Layout);
        if (option.Scheme == MeasurementScheme.Assisted) main.Add(assistance.Layout);
        if (option.Scheme is MeasurementScheme.ExternalLoad or MeasurementScheme.Bodyweight or MeasurementScheme.Assisted) main.Add(reps.Layout);
        if (option.Scheme is MeasurementScheme.Duration or MeasurementScheme.Cardio) main.Add(duration.Layout);
        if (option.Scheme == MeasurementScheme.Cardio) main.Add(distance.Layout);
        var fields = Ui.Stack(Ui.Row([.. main]));
        fields.Spacing = 6;
        var advanced = Ui.Stack(Ui.Row(Slot(kind), Slot(side)), Ui.Row(Slot(rest), Slot(intermediate)));
        advanced.Spacing = 8;
        advanced.IsVisible = target.Kind != SetKind.Work || target.RestSeconds.HasValue || target.IntermediateRestSeconds.HasValue;
        var expand = new Button { Text = "Nastavenia série", BackgroundColor = Colors.Transparent, FontSize = 14, MinimumHeightRequest = 44, Padding = 0 };
        expand.SetDynamicResource(Button.TextColorProperty, "PlanLink");
        expand.Clicked += (_, _) => advanced.IsVisible = !advanced.IsVisible;
        fields.Add(expand); fields.Add(advanced);
        return (fields, () => target with
        {
            Kind = (SetKind)kind.SelectedIndex, Side = (Side)side.SelectedIndex,
            Reps = reps.Read(), Load = load.Read(), Assistance = assistance.Read(),
            Seconds = duration.Read(), Kilometers = distance.Read(),
            RestSeconds = string.IsNullOrWhiteSpace(rest.Text) ? null : ParseInt(rest.Text),
            IntermediateRestSeconds = string.IsNullOrWhiteSpace(intermediate.Text) ? null : ParseInt(intermediate.Text),
            DropParts = kind.SelectedIndex == (int)SetKind.Drop ? target.DropParts : null
        });

        static Border Slot(View child, int inset = 10)
        {
            child.BackgroundColor = Colors.Transparent;
            var slot = new Border
            {
                Content = child, Padding = new Thickness(inset, 0), StrokeThickness = 0,
                StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 13 }
            };
            slot.SetDynamicResource(VisualElement.BackgroundColorProperty, "PlanField");
            return slot;
        }

        static (View Layout, Func<Target?> Read) Field(string title, Target? current)
        {
            var entry = Ui.Entry(title, current is null ? null : current.Min == current.Max ? Number(current.Min) : $"{Number(current.Min)}–{Number(current.Max)}");
            entry.HorizontalTextAlignment = TextAlignment.Center;
            entry.VerticalTextAlignment = TextAlignment.Center;
            entry.Placeholder = "–";
            entry.FontSize = 16;
            entry.BackgroundColor = Colors.Transparent;
            entry.ClearButtonVisibility = ClearButtonVisibility.Never;
            entry.SetDynamicResource(Entry.FontFamilyProperty, "FontStrong");
            var row = new Grid { ColumnDefinitions = [new(28), new(GridLength.Star), new(28)], ColumnSpacing = 0 };
            var minus = new Button { Text = "−", Padding = 0, FontSize = 20, BackgroundColor = Colors.Transparent };
            var plus = new Button { Text = "+", Padding = 0, FontSize = 20, BackgroundColor = Colors.Transparent };
            minus.SetDynamicResource(Button.TextColorProperty, "Accent"); plus.SetDynamicResource(Button.TextColorProperty, "Accent");
            minus.Clicked += (_, _) => Adjust(-1); plus.Clicked += (_, _) => Adjust(1);
            SemanticProperties.SetDescription(minus, $"Znížiť {Texts.Get(title)}");
            SemanticProperties.SetDescription(plus, $"Zvýšiť {Texts.Get(title)}");
            row.Add(minus); row.Add(entry, 1); row.Add(plus, 2);
            var layout = Ui.Stack(Ui.Label(title == "Weight" ? "Váha (kg)" : title, 13, muted: true), Slot(row, 0)); layout.Spacing = 4;
            return (layout, Read);
            Target? Read()
            {
                if (string.IsNullOrWhiteSpace(entry.Text)) return null;
                var parts = entry.Text.Trim().Replace(" ", "").Replace('-', '–').Split('–');
                Rules.Require(parts.Length is 1 or 2, ErrorCode.Validation, "InvalidPrescription");
                var first = ParseNumber(parts[0]); var last = parts.Length == 2 ? ParseNumber(parts[1]) : first;
                Rules.Require(first.HasValue && last.HasValue, ErrorCode.Validation, "InvalidPrescription");
                return new(first!.Value, last!.Value);
            }
            void Adjust(int direction)
            {
                try
                {
                    var value = Read(); var step = title == "Weight" ? 2.5m : title == "Kilometers" ? .1m : 1m;
                    var min = Math.Max(0, (value?.Min ?? 0) + direction * step);
                    var max = Math.Max(min, (value?.Max ?? 0) + direction * step);
                    entry.Text = min == max ? Number(min) : $"{Number(min)}–{Number(max)}";
                }
                catch (GymException) { /* Preserve invalid text for Save validation. */ }
            }
        }
    }

    private FeaturePage BackdatedPage(Guid owner) => StaticPage("Backdated", () =>
    {
        var day = new DatePicker { Date = Rules.LocalDate(Now, Gym.TimeZoneId).AddDays(-1).ToDateTime(TimeOnly.MinValue),
            MaximumDate = Rules.LocalDate(Now, Gym.TimeZoneId).ToDateTime(TimeOnly.MinValue) };
        var name = Ui.Entry("WorkoutName");
        return Ui.Stack(Ui.Label("Backdated", 29, true), Ui.Card(Ui.Stack(name, day, UI.Button("StartWorkout",
            async () =>
            {
                if (day.Date is DateTime time) await StartWorkoutAsync(owner, name.Text ?? "", date: DateOnly.FromDateTime(time));
            }, true))));
    });

    private FeaturePage HistoryPage(Guid owner, bool readOnly)
    {
        FeaturePage? page = null;
        Guid? gymId = null;
        var limit = 20;
        page = Page("History", async ct =>
        {
            var history = await workouts.GetHistoryAsync(new(owner, gymId, Limit: limit), ct);
            var gymsList = (await gyms.SearchGymsAsync("", ct)).Where(gym => gym.Access == AccessStatus.Approved).ToArray();
            var stack = Ui.Stack(Ui.Label("History", 29, true));
            if (_client is not null && owner == _client.Id) stack.Add(Ui.Label(_client.Name, 18, true));
            if (!readOnly)
                stack.Add(UI.OutlineButton("Backdated", () => PushAsync(BackdatedPage(owner))));
            var choices = new[] { Texts.Get("AllGyms") }.Concat(gymsList.Select(gym => gym.Name)).ToArray();
            var filter = Ui.Picker("GymDetail", choices, name => name, Array.FindIndex(gymsList, g => g.Id == gymId) + 1);
            filter.SelectedIndexChanged += async (_, _) =>
            {
                if (filter.SelectedIndex < 0) return;
                gymId = filter.SelectedIndex == 0 ? null : gymsList[filter.SelectedIndex - 1].Id;
                await page!.ReloadAsync();
            };
            stack.Add(filter);
            foreach (var workout in history) stack.Add(WorkoutCard(workout, readOnly: readOnly));
            if (history.Length == 0) stack.Add(Ui.Label("NoHistory", muted: true));
            if (history.Length == limit && limit < 100) stack.Add(UI.Button("LoadMore", async () =>
            {
                limit += 20;
                await page!.ReloadAsync();
            }));
            return stack;
        });
        return page;
    }

    private View WorkoutCard(Workout workout, Guid? option = null, bool readOnly = false) => Ui.Card(Ui.Stack(
        Ui.Label(workout.Name, 18, true), Ui.Label($"{workout.PerformedOn.ToString("d.M.yyyy", Texts.Slovak)} · {workout.GymName}", muted: true),
        UI.Button(option.HasValue ? "PerformanceDetail" : "WorkoutDetail", () => PushAsync(WorkoutDetailPage(workout.Id, option, readOnly)))));

    private FeaturePage WorkoutDetailPage(Guid workoutId, Guid? option, bool readOnly) => Page("WorkoutDetail", async ct =>
    {
        var detail = await workouts.GetWorkoutAsync(workoutId, ct);
        var workout = detail.Workout;
        var owner = detail.OwnerName ?? (workout.OwnerId == Session.Person.Id ? Session.Person.Name : Texts.Get("Client"));
        var actor = detail.AuthorName ?? (workout.ActorId == Session.Person.Id ? Session.Person.Name : Texts.Get("UnknownAuthor"));
        var stack = Ui.Stack(Ui.Label(workout.Name, 29, true), Ui.Card(Ui.Stack(
            Ui.Label($"{workout.GymName} · {workout.PerformedOn.ToString("d.M.yyyy", Texts.Slovak)}", 17, true),
            Ui.Label($"{owner} · {Texts.Get("Author")}: {actor}", muted: true),
            Ui.Label(workout.StartedAt.HasValue && workout.EndedAt.HasValue
                ? Duration((workout.EndedAt.Value - workout.StartedAt.Value).TotalMilliseconds) : Texts.Get("UnknownDuration")),
            Ui.Label(workout.Note ?? ""))));
        foreach (var group in workout.Sets.Where(s => option is null || s.Option.OptionId == option).GroupBy(s => s.Option))
        {
            var sets = Ui.Stack(Ui.Label(group.Key.Name, 20, true), Ui.Label(OptionName(group.Key), muted: true));
            sets.Add(SetTable(group, readOnly ? null : set => PushAsync(RecordedSetPage(set, _ => Task.CompletedTask, null,
                async (reason, input) => { await workouts.ReviseAsync(new(workout.Id, set.Id, input, reason, workout.Version)); }))));
            stack.Add(Ui.Card(sets));
        }
        if (detail.Revisions.Length > 0) stack.Add(Ui.Label("Audit", 19, true));
        foreach (var revision in detail.Revisions)
            stack.Add(Ui.Card(Ui.Label($"{revision.ActorName} · {revision.When.ToLocalTime():d.M. HH:mm}\n{revision.Reason}")));
        if (!readOnly)
            stack.Add(UI.Button("CreatePlanFromWorkout", async () =>
            {
                var created = await plans.CreateFromWorkoutAsync(workout.Id);
                await PushAsync(PlanPage(workout.OwnerId, created.Id));
            }));
        return stack;
    });

    private View ProgressPanel(Workout[] history, OptionSnapshot option)
    {
        var host = new ContentView();
        var sides = history.SelectMany(w => w.Sets).Where(s => s.Option.OptionId == option.OptionId)
            .Select(s => s.Input.Side).Distinct().ToArray();
        if (sides.Length == 0) return Ui.Label("NoHistory");
        var side = Ui.Picker("Side", sides, s => Texts.Get(s.ToString()));
        side.SelectedIndexChanged += (_, _) => Draw();
        Draw();
        return Ui.Stack(side, host);

        void Draw()
        {
            var series = Metrics.Series(history, option.OptionId, sides[Math.Max(0, side.SelectedIndex)]);
            var points = series.Where(p => p.WorkSets > 0).ToArray();
            var panel = Ui.Stack(Ui.Label($"{Texts.Get("WorkoutCount")}: {points.Length}", 17, true));
            if (points.Length > 0)
            {
                var metric = option.Unit == LoadUnit.Level ? "UnitLevel" : option.Scheme == MeasurementScheme.ExternalLoad
                    ? "Weight" : option.Scheme is MeasurementScheme.Duration or MeasurementScheme.Cardio ? "Seconds" : "Reps";
                var values = points.Select(point => metric switch
                {
                    "UnitLevel" => point.MaxLevel.GetValueOrDefault(),
                    "Weight" => point.MaxKg.GetValueOrDefault(),
                    "Seconds" => point.DurationMs / 1000m,
                    _ => point.Reps
                }).ToArray();
                var color = Color.FromArgb(Microsoft.Maui.Controls.Application.Current?.RequestedTheme == AppTheme.Dark
                    ? theme.Active.Dark.Accent : theme.Active.Light.Accent);
                var chart = new GraphicsView { HeightRequest = 142, Drawable = new ProgressChart(values, color) };
                SemanticProperties.SetDescription(chart, Texts.Get(metric));
                panel.Add(Ui.Label($"{Texts.Get(metric)} · {Texts.Get("Date")}"));
                panel.Add(chart);
            }
            foreach (var point in series.Reverse())
            {
                var line = $"{point.Date:d.M.} · {point.WorkSets} {Texts.Get("Sets")} · {point.Warmups} {Texts.Get("Warmups")}";
                if (point.MaxKg is { } kg) line += $" · {Number(kg)} kg";
                if (point.MaxLevel is { } level) line += $" · {Texts.Get("UnitLevel")} {level}";
                if (point.VolumeKg is { } volume) line += $" · {Texts.Get("Volume")} {Number(volume)} kg";
                if (point.EstimatedKg is { } epley) line += $" · e1RM {epley.ToString("0.0", Texts.Slovak)} kg";
                if (point.DurationMs > 0) line += $" · {Duration(point.DurationMs)}";
                if (point.DistanceMeters > 0) line += $" · {Number(point.DistanceMeters / 1000m)} km";
                panel.Add(Ui.Label(line, muted: true));
            }
            host.Content = Ui.Card(panel);
        }
    }

    private sealed class ProgressChart(decimal[] values, Color color) : IDrawable
    {
        public void Draw(ICanvas canvas, RectF dirtyRect)
        {
            var min = Math.Min(0m, values.Min());
            var range = Math.Max(1m, values.Max() - min);
            var x0 = 10f;
            var x1 = dirtyRect.Width - 10f;
            var y0 = dirtyRect.Height - 12f;
            var y1 = 12f;
            canvas.StrokeColor = Colors.Gray;
            canvas.StrokeSize = 1;
            canvas.DrawLine(x0, y0, x1, y0);
            canvas.DrawLine(x0, y0, x0, y1);
            canvas.StrokeColor = color;
            canvas.FillColor = color;
            canvas.StrokeSize = 2;
            PointF? previous = null;
            for (var i = 0; i < values.Length; i++)
            {
                var point = new PointF(x0 + (x1 - x0) * (i + .2f) / Math.Max(1, values.Length - .6f),
                    y0 - (y0 - y1) * (float)((values[i] - min) / range));
                if (previous is { } p) canvas.DrawLine(p, point);
                canvas.FillCircle(point.X, point.Y, 3);
                previous = point;
            }
        }
    }
}
