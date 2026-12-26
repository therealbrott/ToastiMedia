using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Animation.Easings;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;

namespace ToastiMedia;

/// <summary>A notification shaped like a slice of bread that jumps out of a toaster in the corner of the screen. It never takes the keyboard away from what the user is doing.</summary>
public sealed class BreadPop : Window
{
    const double W = 372, H = 336;
    readonly TextBlock _head = Say(17, true), _text = Say(13.5, false), _count = Say(44, true); readonly StackPanel _buttons = new() { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Center };
    readonly Slice _slice = new(); readonly Panel _bread; readonly DispatcherTimer _t = new() { Interval = TimeSpan.FromMilliseconds(100) };
    double _left, _total; bool _shut, _held; string _say = ""; Action? _done;
    public bool Counting { get; private set; }
    public string Shown => $"{_head.Text} | {_count.Text} | {_text.Text} | {string.Join(",", _buttons.Children.OfType<Button>().Select(b => b.Content))} | counting={Counting}";

    static TextBlock Say(double size, bool bold) => new() { FontSize = size, FontWeight = bold ? FontWeight.Bold : FontWeight.Medium, Foreground = Ink, TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap, HorizontalAlignment = HorizontalAlignment.Center };
    static readonly IBrush Ink = new SolidColorBrush(Color.Parse("#2A170B")).ToImmutable();

    public BreadPop()
    {
        Title = "ToastiMedia update"; Width = W; Height = H; CanResize = false; WindowDecorations = WindowDecorations.None; Topmost = true; ShowInTaskbar = false; ShowActivated = false;
        Background = Brushes.Transparent; TransparencyLevelHint = [WindowTransparencyLevel.Transparent]; WindowStartupLocation = WindowStartupLocation.Manual;
        var body = new StackPanel { Spacing = 5, Width = 258, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center, Margin = new(0, 0, 0, 14), Children = { _head, _count, _text, _buttons } };
        _buttons.Margin = new(0, 7, 0, 0);
        _bread = new Panel { Width = W - 22, Height = 286, VerticalAlignment = VerticalAlignment.Bottom, Children = { _slice, body } };
        Content = new Panel { ClipToBounds = true, Children = { _bread, new Slot { Height = 22, VerticalAlignment = VerticalAlignment.Bottom } } };
        Avalonia.Automation.AutomationProperties.SetLiveSetting(_head, Avalonia.Automation.AutomationLiveSetting.Polite);
        _t.Tick += (_, _) => Beat(); Closed += (_, _) => _t.Stop();
    }

    /// <summary>Counts down (which toasts the bread) or simply waits, then runs <paramref name="done"/>.</summary>
    public void Set(string head, string text, double seconds, bool count, Action? done, params (string Text, Action Run)[] buttons)
    {
        _bread.FlowDirection = L.Flow; _head.Text = head; _text.Text = _say = text; _held = false; (_left, _total, Counting, _done) = (seconds, seconds, count, done); _count.IsVisible = count; _count.Text = count ? Math.Ceiling(seconds).ToString("0") : ""; _slice.Heat = count ? .12 : .3; _slice.InvalidateVisual();
        _buttons.Children.Clear(); _buttons.IsVisible = buttons.Length > 0;
        foreach (var (t, run) in buttons)
        {
            var b = new Button { Content = t }.Cls("bread"); if (_buttons.Children.Count > 0) b.Classes.Add("quiet"); b.Click += (_, _) => run();
            _buttons.Children.Add(b);
        }
        _t.Start();
    }

    void Beat()
    {
        if (_shut || _total <= 0) return;
        // It stays for as long as the mouse is on it, and the count starts over when the mouse leaves.
        bool over = Over(); _left = over ? _total : _left - .1;
        if (Counting && over != _held) { _held = over; _text.Text = over ? "Waiting for you. Move the mouse away and it carries on" : _say; }
        if (Counting) { var n = Math.Ceiling(Math.Max(0, _left)).ToString("0"); if (_count.Text != n) _count.Text = n; double h = .12 + .43 * (1 - Math.Max(0, _left) / _total); if (Math.Abs(h - _slice.Heat) > .04) { _slice.Heat = h; _slice.InvalidateVisual(); } }
        if (_left > 0) return; _t.Stop(); var d = _done; Shut(); d?.Invoke();
    }

    /// <summary>Asks Windows where the mouse is, since a window that appears under a still mouse gets no event for it.</summary>
#if TESTHOOK
    public static bool Hover;
    bool Over() => Hover;
#else
    bool Over() => IsPointerOver || GetCursorPos(out var p) && new PixelRect(Position, PixelSize.FromSize(ClientSize, RenderScaling)).Contains(new PixelPoint(p.X, p.Y));
#endif
    [StructLayout(LayoutKind.Sequential)] struct Spot { public int X, Y; }
    [DllImport("user32.dll")] static extern bool GetCursorPos(out Spot p);

    public void Pop(Window near)
    {
        var s = near.IsVisible && near.WindowState != WindowState.Minimized ? near.Screens.ScreenFromWindow(near) : null; s ??= Screens.Primary ?? Screens.All.FirstOrDefault();
        if (s != null) { var a = s.WorkingArea; Position = new(a.Right - (int)((W + 14) * s.Scaling), a.Bottom - (int)(H * s.Scaling)); }
        Fx.Show(_bread, false, "translateY(290px)"); Show(); Dispatcher.UIThread.Post(() => Fx.Show(_bread, true, "translateY(290px)", 520, new BackEaseOut()), DispatcherPriority.Background);
    }

    public void Shut() { if (_shut) return; _shut = true; Counting = false; Fx.Show(_bread, false, "translateY(290px)", 260); DispatcherTimer.RunOnce(Close, Fx.Ms(280)); }

    [DllImport("shell32.dll")] static extern int SHQueryUserNotificationState(out int s);
    /// <summary>Windows says when a full-screen game, film or presentation is running, or the screen is locked.</summary>
    public static bool ScreenBusy() { try { return SHQueryUserNotificationState(out var s) == 0 && s is >= 1 and <= 4; } catch { return false; } }

    sealed class Slice : Control
    {
        public double Heat = .12;
        public override void Render(DrawingContext c)
        {
            var g = Icons.Geo(Icons.Toast); double kx = Bounds.Width / 90, ky = Bounds.Height / 86;
            using var _ = c.PushTransform(Matrix.CreateTranslation(-5, -6) * Matrix.CreateScale(kx, ky));
            c.DrawGeometry(new SolidColorBrush(Themes.Mix(Themes.ToastAt(Math.Min(1, Heat + .3)), Color.Parse("#8A4E1E"), .6)), null, g);
            using var __ = c.PushTransform(Matrix.CreateTranslation(-50, -50) * Matrix.CreateScale(.94, .93) * Matrix.CreateTranslation(50, 50));
            c.DrawGeometry(new RadialGradientBrush { GradientStops = { new(Themes.ToastAt(Math.Max(0, Heat - .1)), 0), new(Themes.ToastAt(Heat), .7), new(Themes.ToastAt(Heat + .15), 1) } }, null, g);
        }
    }

    /// <summary>The top of the toaster the slice comes out of.</summary>
    sealed class Slot : Control
    {
        public override void Render(DrawingContext c)
        {
            var r = new Rect(0, 0, Bounds.Width, Bounds.Height + 10);
            c.DrawRectangle(new LinearGradientBrush { StartPoint = new(0, 0, RelativeUnit.Relative), EndPoint = new(0, 1, RelativeUnit.Relative), GradientStops = { new(Color.Parse("#5B524A"), 0), new(Color.Parse("#2B2520"), 1) } }, null, r, 9, 9);
            c.DrawRectangle(new SolidColorBrush(Color.Parse("#FF6A21")), null, new Rect(16, 3, Bounds.Width - 32, 2.5), 1.2, 1.2, BoxShadows.Parse("0 0 9 1 #C0FF5A1A"));
        }
    }
}
