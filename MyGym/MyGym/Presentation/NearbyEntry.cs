using Microsoft.Maui.Devices.Sensors;
using MyGym.Application;
using MyGym.Core;

namespace MyGym.Presentation;

public sealed partial class AppFlow
{
    private const string LocationPromptPreference = "mygym-nearby-entry-permission-requested";
    private bool _windowStopped;
    private CancellationTokenSource? _nearbyRequest;
    private (Guid Owner, Guid Gym)? _checkedEntry;

    private void ResetNearbyEntry()
    {
        _checkedEntry = null;
        _nearbyRequest?.Cancel();
    }

    private bool CanOfferEntry(FeaturePage page) =>
        !_windowStopped && !_coachingMode && !_navigating && !page.HasPanel &&
        Foreground() == page && _window?.Page is AppShell shell &&
        shell.Navigation.ModalStack.Count == 0 && page.Navigation.NavigationStack.Count <= 1;

    private async Task OfferNearbyEntryAsync(FeaturePage page)
    {
        if (!(OperatingSystem.IsAndroid() || OperatingSystem.IsIOS()) || !CanOfferEntry(page) ||
            _session is not { } session || _gym is not { Coordinates: { } coordinates } gym ||
            !EntryProximity.IsValid(coordinates) || _nearbyRequest is not null)
            return;

        var key = (session.Person.Id, gym.Id);
        if (_checkedEntry == key)
            return;

        _checkedEntry = key;
        using var request = new CancellationTokenSource();
        _nearbyRequest = request;
        var ct = request.Token;
        bool IsCurrent() => !ct.IsCancellationRequested && CanOfferEntry(page) &&
            _session?.Person.Id == key.Item1 && _gym?.Id == key.Item2;

        try
        {
            var history = await visits.GetVisitsAsync(gym.Id, ct);
            if (!IsCurrent() || !EntryProximity.MayOffer(gym, history, Now))
                return;

            var passes = await memberships.GetMembershipsAsync(gym.Id, ct);
            if (!passes.Any(pass => pass.IsUsable(Now)) &&
                (await memberships.GetEntryPartnersAsync(gym.Id, ct)).Length == 0)
                return;
            if (!IsCurrent())
                return;

            var permission = await Permissions.CheckStatusAsync<Permissions.LocationWhenInUse>();
            if (permission is PermissionStatus.Unknown or PermissionStatus.Denied &&
                !Preferences.Default.Get(LocationPromptPreference, false) && IsCurrent())
            {
                Preferences.Default.Set(LocationPromptPreference, true);
                permission = await Permissions.RequestAsync<Permissions.LocationWhenInUse>();
            }
            if (permission != PermissionStatus.Granted || !IsCurrent())
                return;

            var location = await Geolocation.Default.GetLocationAsync(
                new GeolocationRequest(GeolocationAccuracy.High, TimeSpan.FromSeconds(8)), ct);
            if (IsCurrent() && location is not null &&
                EntryProximity.IsNearby(coordinates, new GymCoordinates(location.Latitude, location.Longitude), location.Accuracy))
                await ShowEntrySheetAsync(firstVisitOnly: true, ct: ct);
        }
        catch (OperationCanceledException) { }
        catch (Exception error) when (error is GymException or FeatureNotSupportedException or
            FeatureNotEnabledException or PermissionException or HttpRequestException)
        {
            System.Diagnostics.Debug.WriteLine($"Nearby entry unavailable ({error.GetType().Name}).");
        }
        finally
        {
            _nearbyRequest = null;
            if (ct.IsCancellationRequested && !_windowStopped && Foreground() is FeaturePage current)
                current.Dispatcher.Dispatch(() => _ = OfferNearbyEntryAsync(current));
        }
    }
}
