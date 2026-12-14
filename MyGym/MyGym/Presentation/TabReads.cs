using System.Diagnostics;
using MyGym.Core;

namespace MyGym.Presentation;

public sealed partial class AppFlow
{
    private sealed class TabReads(
        IGymContextService gyms, IVisitService visits, INotificationService notifications,
        IPlanService plans, Gym gym, Guid owner)
    {
        internal TabRead<Gym?> Gym { get; } = new(
            async ct => (await gyms.SearchGymsAsync("", ct)).FirstOrDefault(candidate => candidate.Id == gym.Id),
            Task.FromResult<Gym?>(gym));
        internal TabRead<Visit[]> Visits { get; } = new(ct => visits.GetVisitsAsync(gym.Id, ct));
        internal TabRead<InboxMessage[]> Inbox { get; } = new(notifications.GetInboxAsync);
        internal TabRead<PlanOverview> Plans { get; } = new(ct => plans.GetPlanOverviewAsync(owner, gym.Id, ct));

        internal void Invalidate()
        {
            Gym.Invalidate();
            Visits.Invalidate();
            Inbox.Invalidate();
            Plans.Invalidate();
        }
    }

    private sealed class TabRead<T>(Func<CancellationToken, Task<T>> read, Task<T>? initial = null)
    {
        private Task<T>? _recent = initial;
        private long _started = Stopwatch.GetTimestamp();

        internal Task<T> GetAsync(CancellationToken lifetime, CancellationToken request)
        {
            lifetime.ThrowIfCancellationRequested();
            request.ThrowIfCancellationRequested();
            if (_recent is null || _recent.IsCanceled || _recent.IsFaulted ||
                _recent.IsCompleted && Stopwatch.GetElapsedTime(_started) >= FeaturePage.TabFreshness)
            {
                _started = Stopwatch.GetTimestamp();
                _recent = read(lifetime);
            }
            return _recent.WaitAsync(request);
        }

        internal void Invalidate() => _recent = null;
    }
}
