using Android.Views;
using NativeView = Android.Views.View;

namespace MyGym.Presentation;

internal sealed partial class TapFeedback
{
    private float _slopSquared;
    private float _downX;
    private float _downY;

    private partial void Connect(NativeView view)
    {
        if (_input is Button button)
        {
            button.Pressed += OnPressed;
            button.Released += OnReleased;
            return;
        }

        var slop = ViewConfiguration.Get(view.Context!)!.ScaledTouchSlop;
        _slopSquared = slop * slop;
        view.Touch += OnTouch;
    }

    private partial void Disconnect(NativeView view)
    {
        if (_input is Button button)
        {
            button.Pressed -= OnPressed;
            button.Released -= OnReleased;
        }
        else
            view.Touch -= OnTouch;
    }

    private void OnPressed(object? sender, EventArgs args) => Press();
    private void OnReleased(object? sender, EventArgs args) => Release();

    private void OnTouch(object? sender, NativeView.TouchEventArgs args)
    {
        if (sender is not NativeView view || args.Event is not { } touch)
            return;

        if (_input is (CheckBox or RadioButton or Switch) && _input.GestureRecognizers.Count == 0)
            args.Handled = false; // Standalone controls still receive Android's own touch handling.

        switch (touch.ActionMasked)
        {
            case MotionEventActions.Down when Press():
                _downX = touch.RawX;
                _downY = touch.RawY;
                break;
            case MotionEventActions.Move when _holding:
                var dx = touch.RawX - _downX;
                var dy = touch.RawY - _downY;
                if (dx * dx + dy * dy >= _slopSquared || IsOutside(view, touch))
                    Cancel();
                break;
            case MotionEventActions.Up:
                if (IsOutside(view, touch)) Cancel();
                else Release();
                break;
            case MotionEventActions.Cancel:
            case MotionEventActions.Outside:
            case MotionEventActions.PointerDown:
                Cancel();
                break;
        }
    }

    private static bool IsOutside(NativeView view, MotionEvent touch) =>
        touch.GetX() < 0 || touch.GetX() >= view.Width || touch.GetY() < 0 || touch.GetY() >= view.Height;

    private static partial bool AnimationsEnabled() => Android.Animation.ValueAnimator.AreAnimatorsEnabled();
}
