using Microsoft.Maui.Handlers;
#if ANDROID
using NativeView = Android.Views.View;
#elif IOS
using NativeView = UIKit.UIView;
#endif

namespace MyGym.Presentation;

internal sealed partial class TapFeedback : PlatformBehavior<View>
{
    private const string AnimationName = nameof(TapFeedback);
    private static bool _registered;
    private View? _surface;
    private View? _input;
    private double _restingScale;
    private bool _holding;

    private TapFeedback(View? target) => Target = target;

    private View? Target { get; set; }

    internal static void Register()
    {
        if (_registered)
            return;

        ViewHandler.ViewMapper.AppendToMapping(AnimationName, static (_, view) =>
        {
            if (view is Button or ImageButton or RadioButton or CheckBox or Switch)
                Attach((View)view);
        });
        _registered = true;
    }

    internal static void Attach(View view, View? target = null)
    {
        if (view.Behaviors.OfType<TapFeedback>().FirstOrDefault() is { } feedback)
            feedback.Target ??= target;
        else
            view.Behaviors.Add(new TapFeedback(target));
    }

    protected override void OnAttachedTo(View bindable, NativeView platformView)
    {
        _input = bindable;
        Connect(platformView);
    }

    protected override void OnDetachedFrom(View bindable, NativeView platformView)
    {
        Disconnect(platformView);
        Cancel();
        _input = null;
    }

    private bool Press()
    {
        if (_input is not { IsEnabled: true, IsVisible: true, InputTransparent: false, Window: not null } input ||
            !AnimationsEnabled())
            return false;

        Cancel();
        var surface = Target ?? input;
        _surface = surface;
        _restingScale = surface.Scale;
        _holding = true;
        surface.Scale = _restingScale * .98;
        return true;
    }

    private void Release()
    {
        if (!_holding || _surface is not { } surface)
            return;
        _holding = false;
        if (surface.Handler is null || !AnimationsEnabled())
        {
            Cancel();
            return;
        }

        var scale = _restingScale;
        new Animation(value => surface.Scale = value, surface.Scale, scale)
            .Commit(surface, AnimationName, length: 100, easing: Easing.CubicOut, finished: (_, _) =>
            {
                if (!ReferenceEquals(_surface, surface)) return;
                surface.Scale = scale;
                _surface = null;
            });
    }

    private void Cancel()
    {
        _holding = false;
        if (_surface is not { } surface)
            return;
        _surface = null;
        surface.AbortAnimation(AnimationName);
        surface.Scale = _restingScale;
    }

    private partial void Connect(NativeView view);
    private partial void Disconnect(NativeView view);
    private static partial bool AnimationsEnabled();
}
