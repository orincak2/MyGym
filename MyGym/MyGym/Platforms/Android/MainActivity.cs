using Android.App;
using Android.Content.PM;
using Android.OS;
using Android.Views;
using AndroidX.Core.View;
using MyGym.Presentation;

namespace MyGym
{
    [Activity(Name = "com.companyname.mygym.MainActivity", Theme = "@style/Maui.SplashTheme", MainLauncher = false, Exported = false, LaunchMode = LaunchMode.SingleTask, ConfigurationChanges = ConfigChanges.ScreenSize | ConfigChanges.Orientation | ConfigChanges.UiMode | ConfigChanges.ScreenLayout | ConfigChanges.SmallestScreenSize | ConfigChanges.Density)]
    public class MainActivity : MauiAppCompatActivity
    {
        private TabSwipe? _tabSwipe;
        private FeaturePage? _touchedTab;

        private sealed record TabSwipe(AppShell Shell, FeaturePage Page, float X, float Y, float Density);

        protected override void OnCreate(Bundle? savedInstanceState)
        {
            base.OnCreate(savedInstanceState);
            HideStatusBar();
        }

        public override void OnWindowFocusChanged(bool hasFocus)
        {
            base.OnWindowFocusChanged(hasFocus);
            if (hasFocus)
                HideStatusBar();
            else
            {
                EndTabTouch();
                _tabSwipe = null;
            }
        }

        public override bool DispatchTouchEvent(MotionEvent? motion)
        {
            if (motion is null)
                return base.DispatchTouchEvent(motion);

            var x = motion.RawX;
            var y = motion.RawY;
            var action = motion.ActionMasked;
            if (action == MotionEventActions.Down)
            {
                EndTabTouch();
                var shell = Microsoft.Maui.Controls.Application.Current?.Windows.FirstOrDefault()?.Page as AppShell;
                _touchedTab = shell?.SwipeRoot();
                _touchedTab?.SetTabTouchActive(true);
                _tabSwipe = shell is not null && _touchedTab is { } tab ? BeginTabSwipe(shell, tab, x, y) : null;
            }
            if (action is MotionEventActions.Up or MotionEventActions.Cancel)
                EndTabTouch();

            if (action is MotionEventActions.PointerDown or MotionEventActions.Cancel)
                _tabSwipe = null;
            else if (_tabSwipe is { } swipe)
            {
                var horizontal = x - swipe.X;
                var vertical = Math.Abs(y - swipe.Y);
                if (action == MotionEventActions.Move && vertical > 24 * swipe.Density &&
                    vertical > 1.35 * Math.Abs(horizontal))
                    _tabSwipe = null;

                if (action == MotionEventActions.Up)
                {
                    _tabSwipe = null;
                    if (Math.Abs(horizontal) >= 75 * swipe.Density && Math.Abs(horizontal) > 1.5 * vertical &&
                        swipe.Shell.SwipeDestination(swipe.Page, horizontal > 0 ? -1 : 1) is { } target)
                    {
                        // Cancel the original touch so a dragged button cannot also fire its tap.
                        using var cancel = MotionEvent.Obtain(motion);
                        cancel!.Action = MotionEventActions.Cancel;
                        base.DispatchTouchEvent(cancel);
                        _ = swipe.Shell.SelectTabAsync(target, swipe.Page);
                        return true;
                    }
                }
            }
            return base.DispatchTouchEvent(motion);
        }

        private void EndTabTouch()
        {
            _touchedTab?.SetTabTouchActive(false);
            _touchedTab = null;
        }

        private TabSwipe? BeginTabSwipe(AppShell shell, FeaturePage page, float x, float y)
        {
            if (Window?.DecorView is not { } decor)
                return null;

            var density = Resources?.DisplayMetrics?.Density ?? 1;
            var location = new int[2];
            decor.GetLocationOnScreen(location);
            var windowX = x - location[0];
            if (windowX < 24 * density || windowX > decor.Width - 24 * density)
                return null;

            foreach (var excluded in page.TabSwipeExclusions())
            {
                if (excluded.Handler?.PlatformView is not global::Android.Views.View { IsShown: true } view)
                    continue;
                view.GetLocationOnScreen(location);
                if (x >= location[0] && x < location[0] + view.Width &&
                    y >= location[1] && y < location[1] + view.Height)
                    return null;
            }
            return new TabSwipe(shell, page, x, y, density);
        }

        private void HideStatusBar()
        {
            if (Window is not { } window ||
                WindowCompat.GetInsetsController(window, window.DecorView) is not { } controller)
                return;

            controller.SystemBarsBehavior = WindowInsetsControllerCompat.BehaviorShowTransientBarsBySwipe;
            controller.Hide(WindowInsetsCompat.Type.StatusBars());
        }
    }
}
