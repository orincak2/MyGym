using MyGym.Core;
#if ANDROID
using NativeHandle = Android.Views.View;
using TouchAction = Android.Views.MotionEventActions;
#elif IOS
using NativeHandle = UIKit.UIView;
using UIKit;
#endif

namespace MyGym.Presentation;

public sealed partial class AppFlow
{
    private sealed partial class PlanEditor
    {
        private bool ordering;
        private readonly Dictionary<Guid, View> cards = [];
        private ReorderSession? drag;

        private View OrderControls(PlanItem item)
        {
            var groups = Groups();
            var index = groups.FindIndex(g => g.Any(x => x.Id == item.Id));
            var controls = new HorizontalStackLayout { Spacing = 0, VerticalOptions = LayoutOptions.Center };
            foreach (var direction in new[] { -1, 1 })
            {
                var target = index + direction;
                var icon = Ui.Icon("PlanChevron", 14);
                if (direction < 0) icon.Rotation = 180;
                var button = new Grid { WidthRequest = 44, HeightRequest = 44, Children = { icon } };
                var enabled = target >= 0 && target < groups.Count;
                button.IsEnabled = enabled;
                button.Opacity = enabled ? 1 : .22;
                controls.Add(UI.Tap(button, (direction < 0 ? "Vyššie · " : "Nižšie · ") + item.Option.Name, () =>
                    enabled ? Move(item.Id, groups[target][0].Id) : Task.CompletedTask));
            }
            var grip = new Grid { WidthRequest = 44, HeightRequest = 48, Children = { Ui.Icon("Grip", 19) } };
            SemanticProperties.SetDescription(grip, "Presunúť · " + item.Option.Name);
            grip.Behaviors.Add(new ReorderTouch(this, item.Id, true));
            controls.Add(grip);
            return controls;
        }

        // All cards keep their measured positions while a finger is down. Slides are
        // visual offsets only. A cancelled gesture leaves the document unchanged.
        private sealed class ReorderSession(PlanEditor editor, Guid source, double origin, double touchY)
        {
            private readonly double startScroll = editor.scroll.ScrollY;
            private readonly IDispatcherTimer timer = editor.page.Dispatcher.CreateTimer();
            private readonly List<PlanItem[]> groups = editor.Groups();
            private int from, to;
            private double[] heights = [];
            private double delta, snap;
            private bool scrolling, ending;
            internal Guid Source => source;
            private IEnumerable<View> Block(int index) => groups[index].Select(x => editor.cards[x.Id]);

            internal bool Begin()
            {
                from = to = groups.FindIndex(group => group.Any(x => x.Id == source));
                if (from < 0 || groups.Count < 2 || editor.cards.Values.Any(v => v.Height <= 0)) return false;
                heights = groups.Select(g => g.Sum(x => editor.cards[x.Id].Height + editor.list.Spacing)).ToArray();
                foreach (var card in Block(from))
                {
                    Elevate(card, true);
                    _ = card.ScaleToAsync(1.018, 120, Easing.CubicOut);
                }
                timer.Interval = TimeSpan.FromMilliseconds(20);
                timer.Tick += AutoScroll;
                timer.Start();
                return true;
            }

            internal void Track(double y)
            {
                if (ending) return;
                delta = y - origin;
                Position();
            }

            private void Position()
            {
                var offset = delta + editor.scroll.ScrollY - startScroll;
                var next = from;
                var landing = 0d;
                // Crossing half of the neighbour's own height opens its slot.
                while (next + 1 < heights.Length && offset > landing + heights[next + 1] / 2)
                    landing += heights[++next];
                while (next > 0 && offset < landing - heights[next - 1] / 2)
                    landing -= heights[--next];
                snap = landing;
                foreach (var card in Block(from)) card.TranslationY = offset;
                if (next == to) return;
                for (var i = 0; i < groups.Count; i++)
                {
                    if (i == from) continue;
                    int Shift(int target) => i > from && i <= target ? -1 : i < from && i >= target ? 1 : 0;
                    if (Shift(to) == Shift(next)) continue;
                    foreach (var card in Block(i))
                        _ = card.TranslateToAsync(0, Shift(next) * heights[from], 170, Easing.CubicOut);
                }
                to = next;
            }

            private async void AutoScroll(object? sender, EventArgs args)
            {
                if (ending || scrolling || !editor.scroll.IsLoaded) return;
                var scroll = editor.scroll;
                var y = touchY + delta;
                var top = editor.list.Padding.Top + 48;
                var bottom = scroll.Height - editor.list.Padding.Bottom - 48;
                var speed = y < top ? y - top : y > bottom ? y - bottom : 0;
                if (speed == 0) return;
                var max = Math.Max(0, scroll.ContentSize.Height - scroll.Height);
                var target = Math.Clamp(scroll.ScrollY + Math.Clamp(speed * .2, -10, 10), 0, max);
                if (Math.Abs(scroll.ScrollY - target) < .5) return;
                scrolling = true;
                try
                {
                    await scroll.ScrollToAsync(0, target, false);
                    if (!ending) Position();
                }
                catch (OperationCanceledException) { }
                finally { scrolling = false; }
            }

            private static void Elevate(View card, bool active)
            {
#if ANDROID
                if (card.Handler?.PlatformView is Android.Views.View view)
                    view.TranslationZ = active ? 12 : 0;
#elif IOS
                if (card.Handler?.PlatformView is UIView view)
                    view.Layer.ZPosition = active ? 12 : 0;
#endif
            }

            internal void Cancel()
            {
                ending = true;
                timer.Stop();
                timer.Tick -= AutoScroll;
                foreach (var card in editor.cards.Values)
                {
                    card.CancelAnimations();
                    card.TranslationY = 0;
                    card.Scale = 1;
                    Elevate(card, false);
                }
            }

            internal async Task Finish(bool commit)
            {
                if (ending) return;
                ending = true;
                timer.Stop();
                var target = commit ? snap : 0;
                var tasks = new List<Task>();
                foreach (var card in Block(from))
                {
                    tasks.Add(card.TranslateToAsync(0, target, 145, Easing.CubicOut));
                    tasks.Add(card.ScaleToAsync(1, 145, Easing.CubicOut));
                }
                if (!commit)
                    foreach (var card in editor.cards.Values.Except(Block(from)))
                        tasks.Add(card.TranslateToAsync(0, 0, 145, Easing.CubicOut));
                await Task.WhenAll(tasks);
                if (!ReferenceEquals(editor.drag, this)) return;
                editor.CancelReorder();
                if (commit && from != to) await editor.Move(source, groups[to][0].Id);
            }
        }

        private bool BeginReorder(Guid id, double y, double local)
        {
            if (drag is not null || !cards.TryGetValue(id, out var card)) return false;
            var touchY = card.Y + local + scroll.Padding.Top - scroll.ScrollY;
            var session = new ReorderSession(this, id, y, touchY);
            if (!session.Begin()) return false;
            drag = session;
            return true;
        }

        private void CancelReorder()
        {
            var previous = drag;
            drag = null;
            previous?.Cancel();
        }

        private sealed class ReorderTouch(PlanEditor editor, Guid id, bool immediate) : PlatformBehavior<View>
        {
#if ANDROID
            private int sequence;
            private float x, y, local, density, slop;
            private bool held;
            protected override void OnAttachedTo(View bindable, NativeHandle native)
            {
                density = native.Resources?.DisplayMetrics?.Density ?? 1;
                slop = Android.Views.ViewConfiguration.Get(native.Context!)!.ScaledTouchSlop;
                native.Touch += Touch;
            }

            protected override void OnDetachedFrom(View bindable, NativeHandle native)
            {
                sequence++;
                native.Touch -= Touch;
                if (held) { native.Parent?.RequestDisallowInterceptTouchEvent(false); editor.CancelReorder(); }
                held = false;
            }

            private void Touch(object? sender, NativeHandle.TouchEventArgs args)
            {
                if (sender is not NativeHandle native || args.Event is not { } e) return;
                if (immediate || held) args.Handled = true;
                switch (e.ActionMasked)
                {
                    case TouchAction.Down:
                        var token = ++sequence;
                        x = e.RawX; y = e.RawY; local = e.GetY();
                        void Start()
                        {
                            if (token != sequence || !native.IsAttachedToWindow) return;
                            held = editor.BeginReorder(id, y / density, local / density);
                            if (!held) return;
                            native.Parent?.RequestDisallowInterceptTouchEvent(true);
                            native.PerformHapticFeedback(Android.Views.FeedbackConstants.LongPress);
                        }
                        if (immediate) Start();
                        else editor.page.Dispatcher.DispatchDelayed(TimeSpan.FromMilliseconds(340), Start);
                        break;
                    case TouchAction.Move:
                        if (held) editor.drag?.Track(e.RawY / density);
                        else if (Math.Abs(e.RawX - x) > slop || Math.Abs(e.RawY - y) > slop) sequence++;
                        break;
                    case TouchAction.PointerDown:
                    case TouchAction.Up:
                    case TouchAction.Cancel:
                        sequence++;
                        if (!held) break;
                        held = false;
                        native.Parent?.RequestDisallowInterceptTouchEvent(false);
                        var commit = e.ActionMasked == TouchAction.Up;
                        if (editor.drag is { } current)
                            _ = editor.UI.GuardAsync(() => current.Finish(commit));
                        break;
                }
            }
#elif IOS
            private UILongPressGestureRecognizer? recognizer;
            protected override void OnAttachedTo(View bindable, NativeHandle native)
            {
                native.UserInteractionEnabled = true;
                recognizer = new UILongPressGestureRecognizer(gesture =>
                {
                    var y = gesture.LocationInView(native.Window).Y;
                    if (gesture.State == UIGestureRecognizerState.Began)
                        editor.BeginReorder(id, y, gesture.LocationInView(native).Y);
                    else if (editor.drag is { } current && current.Source == id)
                    {
                        if (gesture.State == UIGestureRecognizerState.Changed) current.Track(y);
                        else
                        {
                            var commit = gesture.State == UIGestureRecognizerState.Ended;
                            _ = editor.UI.GuardAsync(() => current.Finish(commit));
                        }
                    }
                }) { MinimumPressDuration = immediate ? .01 : .34, AllowableMovement = 10, CancelsTouchesInView = true };
                native.AddGestureRecognizer(recognizer);
            }

            protected override void OnDetachedFrom(View bindable, NativeHandle native)
            {
                if (recognizer is null) return;
                native.RemoveGestureRecognizer(recognizer);
                recognizer.Dispose();
                recognizer = null;
                if (editor.drag?.Source == id) editor.CancelReorder();
            }
#endif
        }
    }
}
