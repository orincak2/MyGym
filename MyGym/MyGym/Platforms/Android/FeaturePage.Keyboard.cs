using Android.Views;
using AndroidX.Core.View;
using System.Runtime.Versioning;
using NativeView = Android.Views.View;
using NativeWindow = Android.Views.Window;

namespace MyGym.Presentation;

public partial class FeaturePage
{
    private static readonly SafeAreaEdges SystemArea = new(
        SafeAreaRegions.Container, SafeAreaRegions.Container, SafeAreaRegions.Container, SafeAreaRegions.Container);
    private NativeWindow? _keyboardWindow;
    private NativeView? _keyboardRoot;
    private ViewTreeObserver? _keyboardObserver;
    private readonly Android.Graphics.Rect _visibleFrame = new();
    private readonly int[] _rootCoordinates = new int[2];
    private SoftInput _originalInputMode;
    private bool _changedInputMode;

    partial void StartKeyboardAvoidance()
    {
        if (_keyboardWindow is not null || Root.Handler?.PlatformView is not NativeView root ||
            Platform.CurrentActivity?.Window is not { DecorView: { } decor } window)
            return;

        _keyboardWindow = window;
        _keyboardRoot = root;
        _originalInputMode = window.Attributes?.SoftInputMode ?? SoftInput.AdjustUnspecified;
        _changedInputMode = (_originalInputMode & SoftInput.MaskAdjust) != SoftInput.AdjustResize;
        if (_changedInputMode)
            window.SetSoftInputMode((_originalInputMode & ~SoftInput.MaskAdjust) | SoftInput.AdjustResize);

        _keyboardObserver = decor.ViewTreeObserver;
        if (_keyboardObserver is { IsAlive: true })
            _keyboardObserver.GlobalLayout += OnKeyboardLayout;
        if (OperatingSystem.IsAndroidVersionAtLeast(30))
            root.SetWindowInsetsAnimationCallback(new KeyboardAnimation(UpdateKeyboardPadding));
        UpdateKeyboardPadding();
    }

    partial void StopKeyboardAvoidance()
    {
        if (_keyboardWindow is not { } window)
            return;

        if (_keyboardObserver is { IsAlive: true })
            _keyboardObserver.GlobalLayout -= OnKeyboardLayout;
        if (OperatingSystem.IsAndroidVersionAtLeast(30))
            _keyboardRoot?.SetWindowInsetsAnimationCallback(null);
        if (_changedInputMode)
            window.SetSoftInputMode(_originalInputMode);
        _keyboardObserver = null;
        _keyboardRoot = null;
        _keyboardWindow = null;
        Root.Padding = 0;
    }

    private void OnKeyboardLayout(object? sender, EventArgs args) => UpdateKeyboardPadding();

    private void UpdateKeyboardPadding()
    {
        if (_keyboardRoot is not { Height: > 0 } root || _keyboardWindow?.DecorView is not { } decor)
            return;

        var density = root.Resources?.DisplayMetrics?.Density ?? 1f;
        root.GetLocationOnScreen(_rootCoordinates);
        var rootBottom = _rootCoordinates[1] + root.Height;
        decor.GetWindowVisibleDisplayFrame(_visibleFrame);
        var visibleBottom = _visibleFrame.Bottom > 0 ? _visibleFrame.Bottom : rootBottom;
        var ime = ViewCompat.GetRootWindowInsets(decor)?.GetInsets(WindowInsetsCompat.Type.Ime())?.Bottom ?? 0;
        if (OperatingSystem.IsAndroidVersionAtLeast(30) &&
            Platform.CurrentActivity?.WindowManager?.CurrentWindowMetrics is { } metrics)
        {
            ime = Math.Max(ime, metrics.WindowInsets?.GetInsets(WindowInsets.Type.Ime())?.Bottom ?? 0);
            if (ime > 0)
                visibleBottom = Math.Min(visibleBottom, metrics.Bounds.Bottom - ime);
        }

        // AdjustResize may already have shortened the viewport. Only compensate for overlap that remains.
        var overlap = Math.Max(0, rootBottom - visibleBottom) / density;
        var padding = ime > 0 || overlap > 96 ? overlap : 0;
        if (Math.Abs(Root.Padding.Bottom - padding) > .5)
            Root.Padding = new Thickness(0, 0, 0, padding);
    }

    [SupportedOSPlatform("android30.0")]
    private sealed class KeyboardAnimation(Action update)
        : WindowInsetsAnimation.Callback((int)WindowInsetsAnimationDispatchMode.ContinueOnSubtree)
    {
        public override WindowInsets OnProgress(WindowInsets insets, IList<WindowInsetsAnimation> runningAnimations)
        {
            update();
            return insets;
        }

        public override void OnEnd(WindowInsetsAnimation animation) => update();
    }
}
