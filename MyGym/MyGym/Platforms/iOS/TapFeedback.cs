using CoreGraphics;
using Foundation;
using UIKit;

namespace MyGym.Presentation;

internal sealed partial class TapFeedback
{
    private PressObserver? _observer;

    private partial void Connect(UIView view)
    {
        _observer = new PressObserver(this);
        view.AddGestureRecognizer(_observer);
    }

    private partial void Disconnect(UIView view)
    {
        if (_observer is null)
            return;
        view.RemoveGestureRecognizer(_observer);
        _observer.Dispose();
        _observer = null;
    }

    private static partial bool AnimationsEnabled() => !UIAccessibility.IsReduceMotionEnabled;

    // Observe pressure without taking ownership away from the tap or scroll recognizer.
    private sealed class PressObserver : UIGestureRecognizer
    {
        private const double MovementLimitSquared = 8 * 8;
        private readonly TapFeedback _feedback;
        private CGPoint _down;
        private bool _tracking;

        internal PressObserver(TapFeedback feedback)
        {
            _feedback = feedback;
            CancelsTouchesInView = false;
            DelaysTouchesBegan = false;
            DelaysTouchesEnded = false;
        }

        public override bool CanPreventGestureRecognizer(UIGestureRecognizer preventedGestureRecognizer) => false;

        public override void TouchesBegan(NSSet touches, UIEvent evt)
        {
            if (_tracking || touches.Count != 1 || touches.AnyObject is not UITouch touch ||
                !OwnsTouch(touch.View) || !_feedback.Press())
            {
                Finish(released: false);
                return;
            }
            _down = touch.LocationInView(View?.Window);
            _tracking = true;
        }

        public override void TouchesMoved(NSSet touches, UIEvent evt)
        {
            if (!_tracking || touches.AnyObject is not UITouch touch)
                return;
            var point = touch.LocationInView(View?.Window);
            var dx = point.X - _down.X;
            var dy = point.Y - _down.Y;
            if (dx * dx + dy * dy >= MovementLimitSquared || IsOutside(touch))
                Finish(released: false);
        }

        public override void TouchesEnded(NSSet touches, UIEvent evt) =>
            Finish(released: touches.AnyObject is UITouch touch && !IsOutside(touch));

        public override void TouchesCancelled(NSSet touches, UIEvent evt) => Finish(released: false);

        public override void Reset()
        {
            base.Reset();
            if (_tracking) _feedback.Cancel();
            _tracking = false;
        }

        private bool IsOutside(UITouch touch) => View is { } view && !view.Bounds.Contains(touch.LocationInView(view));

        private bool OwnsTouch(UIView? hit)
        {
            for (var child = hit; child is not null && child != View; child = child.Superview)
                if (child.GestureRecognizers?.Any(gesture => gesture is PressObserver) == true)
                    return false;
            return true;
        }

        private void Finish(bool released)
        {
            if (_tracking)
            {
                _tracking = false;
                if (released) _feedback.Release();
                else _feedback.Cancel();
            }
            State = UIGestureRecognizerState.Failed;
        }
    }
}
