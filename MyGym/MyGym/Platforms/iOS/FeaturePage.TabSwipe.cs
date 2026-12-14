using UIKit;

namespace MyGym.Presentation;

public partial class FeaturePage
{
    internal void AttachTabSwipe(Func<int, bool> canSwipe, Func<int, Task> navigate)
    {
        var left = Create(UISwipeGestureRecognizerDirection.Left, 1);
        var right = Create(UISwipeGestureRecognizerDirection.Right, -1);
        Root.HandlerChanging += (_, args) =>
        {
            if (args.OldHandler?.PlatformView is not UIView old)
                return;
            old.RemoveGestureRecognizer(left);
            old.RemoveGestureRecognizer(right);
        };
        Root.HandlerChanged += (_, _) => Attach();
        Attach();

        void Attach()
        {
            if (Root.Handler?.PlatformView is not UIView view)
                return;
            view.AddGestureRecognizer(left);
            view.AddGestureRecognizer(right);
        }

        UISwipeGestureRecognizer Create(UISwipeGestureRecognizerDirection direction, int step) =>
            new(() => _ = navigate(step))
            {
                Direction = direction,
                CancelsTouchesInView = true,
                ShouldReceiveTouch = (_, touch) =>
                {
                    if (!canSwipe(step) || Root.Handler?.PlatformView is not UIView root)
                        return false;
                    var position = touch.LocationInView(root);
                    return position.X >= 24 && position.X <= root.Bounds.Width - 24 &&
                        !TabSwipeExclusions().Any(excluded =>
                            excluded.Handler?.PlatformView is UIView { Hidden: false } area &&
                            area.Bounds.Contains(touch.LocationInView(area)));
                }
            };
    }
}
