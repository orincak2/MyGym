using MyGym.Application;
using MyGym.Core;
using MyGym.Infrastructure.DemoLocal;
using MyGym.Infrastructure.Persistence;

namespace MyGym.Infrastructure.Tests;

internal sealed class DemoFixture : IAsyncDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "mygym-tests", Guid.NewGuid().ToString("N"));
    internal DemoClock Clock { get; } = new();
    internal DemoFaults Faults { get; } = new();
    internal SqliteDatabase Database { get; private set; } = null!;
    internal DemoService Service { get; private set; } = null!;
    internal IWorkoutDraftStore Drafts { get; private set; } = null!;
    internal WorkoutRuntime Runtime { get; private set; } = null!;
    internal string PathToDatabase => Path.Combine(_directory, "demo.db");

    internal DemoFixture() => Reopen();

    internal void Reopen()
    {
        Database = new(PathToDatabase, true, DemoSeed.Create(Clock));
        Service = new(Database, Clock, Faults);
        Drafts = new DraftStore(Database, Service, DataMode.DemoLocal);
        Runtime = new WorkoutRuntime(Drafts, Service, Service, Service, Clock);
    }

    internal Task<Session> Login(string username = "martin") =>
        Service.SignInAsync(new(username + "@example.test", DemoSeed.Password), TestContext.Current.CancellationToken);

    internal async Task<Gym> GetGym(Guid id) => (await Service.SearchGymsAsync("")).Single(g => g.Id == id);

    internal async Task<OptionSnapshot> Option(string source = "0739", Guid? gym = null)
    {
        var id = Guid.Parse("6ae14fea-82ea-4ea3-9000-" + source.PadLeft(12, '0'));
        var detail = await Service.GetExerciseAsync(gym ?? DemoSeed.Century, id);
        return Rules.Snapshot(detail.Options.First(option => option.Availability == Availability.Available));
    }

    internal async Task<WorkoutDraft> Draft(Guid? owner = null, string exercise = "0739", DateOnly? day = null)
    {
        var draft = await Runtime.StartAsync(owner ?? DemoSeed.Member, await GetGym(DemoSeed.Century), "Test tréning",
            performedOn: day);
        draft = await Runtime.AddExerciseAsync(draft, await Option(exercise));
        return await Runtime.OpenSetAsync(draft, draft.Items[0].Id);
    }

    public ValueTask DisposeAsync()
    {
        if (Directory.Exists(_directory))
        {
            var basePath = Path.GetFullPath(Path.Combine(Path.GetTempPath(), "mygym-tests")) + Path.DirectorySeparatorChar;
            var target = Path.GetFullPath(_directory);
            if (target.StartsWith(basePath, StringComparison.OrdinalIgnoreCase))
                Directory.Delete(target, true);
        }
        return ValueTask.CompletedTask;
    }
}
