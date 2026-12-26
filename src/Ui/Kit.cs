using System.Globalization;
using Avalonia;
using Avalonia.Animation;
using Avalonia.Animation.Easings;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Transformation;
using Avalonia.Threading;

namespace ToastiMedia;

public static class Icons
{
    public const string Play = "M7 4v16l13-8z", Pause = "M6 4h4v16H6zM14 4h4v16h-4z", Next = "M16 5h2v14h-2zM4 5v14l11-7z", Prev = "M6 5h2v14H6zM20 5v14L9 12z",
        Fwd = "M2 5v14l10-7zM12 5v14l10-7z", Back = "M12 5v14L2 12zM22 5v14L12 12z",
        Vol = "M3 9v6h4l6 5V4L7 9zM15 8.5v7a4 4 0 0 0 0-7zM15 4v2a6.3 6.3 0 0 1 0 12v2a8.3 8.3 0 0 0 0-16z", VolLow = "M3 9v6h4l6 5V4L7 9zM15 8.5v7a4 4 0 0 0 0-7z",
        Mute = "M3 9v6h4l6 5V4L7 9zM15.4 8 14 9.4 16.6 12 14 14.6l1.4 1.4 2.6-2.6 2.6 2.6 1.4-1.4L19.4 12 22 9.4 20.600 8 18 10.600z",
        Full = "M4 4h6v2H6v4H4zM14 4h6v6h-2V6h-4zM4 14h2v4h4v2H4zM18 14h2v6h-6v-2h4z", Unfull = "M8 4h2v6H4V8h4zM14 4h2v4h4v2h-6zM4 14h6v6H8v-4H4zM14 14h6v2h-4v4h-2z",
        List = "M3 5h13v2H3zM3 10h13v2H3zM3 15h8v2H3zM14 13v8l7-4z", Cc = "M3 5h18v14H3zM5 7v10h14V7zM7 10h4v1.600H8.600v.800H11V14H7zM13 10h4v1.600h-2.400v.800H17V14h-4z",
        Audio = "M9 4l11-2v13.500a3 3 0 1 1-2-2.800V7l-7 1.300v9.200a3 3 0 1 1-2-2.800z",
        Gear = "M10.300 2h3.400l.5 2.700 1.900.8 2.300-1.600 2.400 2.400-1.600 2.300.8 1.900 2.700.5v3.400l-2.700.5-.8 1.900 1.600 2.300-2.400 2.400-2.300-1.600-1.900.8-.5 2.700h-3.400l-.5-2.700-1.900-.8-2.300 1.600-2.400-2.400 1.600-2.300-.8-1.900L1.300 14v-3.400l2.700-.5.8-1.900-1.600-2.300 2.400-2.400 2.300 1.600 1.900-.8zM12 8.500a3.500 3.500 0 1 0 0 7 3.500 3.500 0 0 0 0-7z",
        Close = "M5.400 4 4 5.400 10.600 12 4 18.600 5.400 20 12 13.400 18.600 20 20 18.600 13.400 12 20 5.400 18.600 4 12 10.600z", Min = "M4 11h16v2H4z", Max = "M4 4h16v16H4zM6 6v12h12V6z",
        Camera = "M8 5l1.500-2h5L16 5h5v15H3V5zM12 8a4.500 4.500 0 1 0 0 9 4.500 4.500 0 0 0 0-9zM12 10a2.500 2.500 0 1 1 0 5 2.500 2.500 0 0 1 0-5z",
        Shuffle = "M16 4l5 4-5 4V9h-2.200l-7 8H3v-2h2.900l7-8H16zM3 7h3.800l2 2.300-1.300 1.500L5.900 9H3zM12.300 13.500l1.500 1.500H16v-3l5 4-5 4v-3h-3.100l-2-2z",
        Loop = "M7 5h10a4 4 0 0 1 4 4v3h-2V9a2 2 0 0 0-2-2H7v3L3 6l4-4zM17 19H7a4 4 0 0 1-4-4v-3h2v3a2 2 0 0 0 2 2h10v-3l4 4-4 4z",
        Folder = "M3 5h6l2 2h10v12H3z", Plus = "M11 4h2v7h7v2h-7v7h-2v-7H4v-2h7z", Phone = "M7 2h10v20H7zM9 5v12h6V5zM11 18.500v1.500h2v-1.500z", Grid = "M4 4h7v7H4zM13 4h7v7h-7zM4 13h7v7H4zM13 13h7v7h-7z",
        Clock = "M12 3a9 9 0 1 0 0 18 9 9 0 0 0 0-18zM12 5a7 7 0 1 1 0 14 7 7 0 0 1 0-14zM11 7h2v4.600l3.200 1.900-1 1.700L11 12.700z", Globe = "M12 3a9 9 0 1 0 0 18 9 9 0 0 0 0-18zM11 5.100V8H8.900C9.400 6.600 10.100 5.500 11 5.100zM13 5.100c.9.400 1.600 1.500 2.100 2.900H13zM6.700 8H5.300A7 7 0 0 1 7.800 5.800 10 10 0 0 0 6.700 8zM17.300 8a10 10 0 0 0-1.100-2.200A7 7 0 0 1 18.700 8zM5.300 16h1.400c.3.800.6 1.600 1.100 2.200A7 7 0 0 1 5.300 16zM17.300 16h1.400a7 7 0 0 1-2.500 2.200c.5-.6.8-1.400 1.100-2.200zM8.900 16H11v2.900c-.9-.4-1.600-1.500-2.100-2.900zM13 18.900V16h2.100c-.5 1.400-1.200 2.500-2.100 2.900zM5.100 10h1.200v4H5.100zM8.300 10H11v4H8.300zM13 10h2.700v4H13zM17.700 10h1.200v4h-1.200z",
        Down = "M11 3h2v9.200l3.600-3.600L18 10l-6 6-6-6 1.400-1.400 3.600 3.600zM4 18h16v2H4z",
        Trash = "M9 3h6l1 2h4v2H4V5h4zM6 8h12l-1 13H7z", Save = "M4 4h13l3 3v13H4zM7 6v5h9V6zM8 14v4h8v-4z", ArrowL = "M11 5l1.400 1.400L7.800 11H20v2H7.800l4.600 4.600L11 19l-7-7z", Pin = "M8 3h8v2l-1.500 1v5l3 3v2H13v6h-2v-6H6.500v-2l3-3V6L8 5z",
        Toast = "M50 8C78 8 94 18 94 34 94 44 88 49 84 52V84Q84 92 76 92H24Q16 92 16 84V52C12 49 6 44 6 34 6 18 22 8 50 8Z";

    static readonly Dictionary<string, Geometry> Cache = new();
    public static Geometry Geo(string d) => Cache.TryGetValue(d, out var g) ? g : Cache[d] = Geometry.Parse(d);
    /// <summary>Icons share a 24-unit box, so different shapes keep the same optical size.</summary>
    public static Control Of(string d, double size = 20)
    {
        var p = new Avalonia.Controls.Shapes.Path { Data = Geo(d), Width = 24, Height = 24 };
        p.Bind(Avalonia.Controls.Shapes.Shape.FillProperty, new Avalonia.Data.Binding("Foreground") { RelativeSource = new(Avalonia.Data.RelativeSourceMode.FindAncestor) { AncestorType = typeof(Button) } });
        return new Viewbox { Width = size, Height = size, Child = p };
    }
}

public static class Fx
{
    public static bool On = true; public static double Speed = 1;
    public static TimeSpan Ms(double ms) => TimeSpan.FromMilliseconds(On ? ms / Math.Max(.25, Speed) : 0);
    static readonly AttachedProperty<int> Ver = AvaloniaProperty.RegisterAttached<Control, int>("FxVer", typeof(Fx));
    static readonly AttachedProperty<bool?> Shown = AvaloniaProperty.RegisterAttached<Control, bool?>("FxShown", typeof(Fx));

    /// <summary>Fades and slides a control in or out. <paramref name="off"/> is its transform while hidden.</summary>
    public static void Show(Control c, bool show, string off = "translateY(12px)", double ms = 200, Easing? ease = null)
    {
        if (c.GetValue(Shown) == show) return;
        bool first = c.GetValue(Shown) == null;
        c.SetValue(Shown, show);
        int v = c.GetValue(Ver) + 1; c.SetValue(Ver, v);
        var hidden = TransformOperations.Parse(off); var none = TransformOperations.Parse(off.StartsWith("scale") ? "scale(1)" : off.StartsWith("translateX") ? "translateX(0px)" : "translateY(0px)");
        if (!On || first && !show) { c.Transitions = null; c.Opacity = show ? 1 : 0; c.RenderTransform = show ? none : hidden; c.IsVisible = show; return; }
        if (first) { c.Transitions = null; c.Opacity = 0; c.RenderTransform = hidden; }
        c.IsVisible = true;
        c.Transitions = new Transitions
        {
            new DoubleTransition { Property = Visual.OpacityProperty, Duration = Ms(ms * .8) },
            new TransformOperationsTransition { Property = Visual.RenderTransformProperty, Duration = Ms(ms), Easing = show ? ease ?? new CubicEaseOut() : new CubicEaseIn() }
        };
        c.Opacity = show ? 1 : 0; c.RenderTransform = show ? none : hidden;
        if (!show) DispatcherTimer.RunOnce(() => { if (c.GetValue(Ver) == v) c.IsVisible = false; }, Ms(ms));
    }

    public static bool IsShown(Control c) => c.GetValue(Shown) == true;
}

public static class Ui
{
    public static T Cls<T>(this T c, params string[] n) where T : StyledElement { foreach (var x in n) c.Classes.Add(x); return c; }
    public static T Res<T>(this T c, AvaloniaProperty p, string key) where T : StyledElement { c[!p] = new Avalonia.Markup.Xaml.MarkupExtensions.DynamicResourceExtension(key); return c; }
    public static T At<T>(this T c, int col = 0, int row = 0) where T : Control { Grid.SetColumn(c, col); Grid.SetRow(c, row); return c; }

    public static TextBlock Text(string s, params string[] cls) => new TextBlock { Text = s, VerticalAlignment = VerticalAlignment.Center }.Cls(cls);

    public static Button Icon(string icon, string tip, Action click, double size = 20)
    {
        var b = new Button { Content = Icons.Of(icon, size), Focusable = false }.Cls("icon");
        ToolTip.SetTip(b, tip); Avalonia.Automation.AutomationProperties.SetName(b, L.T(tip));
        ToolTip.SetPlacement(b, PlacementMode.Top);
        b.Click += (_, _) => click();
        return b;
    }

    public static Button Btn(string text, Action click, bool accent = false)
    {
        var b = new Button { Content = text }; if (accent) b.Classes.Add("accent");
        b.Click += (_, _) => click(); return b;
    }

    public static Button Row(string text, bool on, Action click)
    {
        var b = new Button { Content = new TextBlock { Text = text, TextTrimming = TextTrimming.CharacterEllipsis } }.Cls("row"); if (on) b.Classes.Add("on");
        b.Click += (_, _) => click(); return b;
    }

    public static StackPanel Stack(double gap, params Control[] c) { var s = new StackPanel { Spacing = gap }; s.Children.AddRange(c); return s; }
    public static StackPanel Line(double gap, params Control[] c) { var s = new StackPanel { Spacing = gap, Orientation = Orientation.Horizontal }; s.Children.AddRange(c); return s; }

    public static string Time(double s)
    {
        if (double.IsNaN(s) || s < 0) s = 0;
        var t = TimeSpan.FromSeconds(Math.Min(s, 3.5e6));
        return t.TotalHours >= 1 ? $"{(int)t.TotalHours}:{t.Minutes:00}:{t.Seconds:00}" : $"{t.Minutes}:{t.Seconds:00}";
    }

    public static string KeyName(KeyEventArgs e)
    {
        var m = e.KeyModifiers; string s = "";
        if (m.HasFlag(KeyModifiers.Control)) s += "Ctrl+"; if (m.HasFlag(KeyModifiers.Shift)) s += "Shift+"; if (m.HasFlag(KeyModifiers.Alt)) s += "Alt+";
        return s + (e.Key == Key.None ? e.PhysicalKey.ToString() : e.Key.ToString());
    }

    public static string Pretty(string k) => k.Replace("OemPlus", "+").Replace("OemMinus", "-").Replace("OemComma", ",").Replace("OemPeriod", ".").Replace("OemOpenBrackets", "[").Replace("OemCloseBrackets", "]").Replace("Oem6", "]").Replace("Oem4", "[")
        .Replace("PageDown", "Page down").Replace("PageUp", "Page up").Replace("Prior", "Page up").Replace("Return", "Enter");
}

/// <summary>The app mark: a slice of toast with a play button burnt into it.</summary>
public sealed class ToastMark : Control
{
    public ToastMark() => this.Ltr();

    public override void Render(DrawingContext c)
    {
        double k = Math.Min(Bounds.Width, Bounds.Height) / 100;
        using var _ = c.PushTransform(Matrix.CreateScale(k, k));
        var g = Icons.Geo(Icons.Toast);
        c.DrawGeometry(new SolidColorBrush(Color.Parse("#A8632A")), null, g);
        using (c.PushTransform(Matrix.CreateTranslation(-50, -51) * Matrix.CreateScale(.84, .84) * Matrix.CreateTranslation(50, 51)))
            c.DrawGeometry(new SolidColorBrush(Color.Parse("#F3C579")), null, g);
        c.DrawGeometry(new SolidColorBrush(Color.Parse("#6B3A17")), new Pen(new SolidColorBrush(Color.Parse("#6B3A17")), 6, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round), Geometry.Parse("M41 38V70L67 54Z"));
    }
}

/// <summary>The volume handle as a slice of bread: dough when quiet, golden in the middle, burnt and smoking at the top.</summary>
public sealed class BreadKnob : Control
{
    const double Size = 26, Puff = 2600; readonly Slider _s; bool _burnt; long _since = -10000;
    static readonly Geometry Slice = Geometry.Parse("M50 8C78 8 94 18 94 34 94 44 88 49 84 52V84Q84 92 76 92H24Q16 92 16 84V52C12 49 6 44 6 34 6 18 22 8 50 8Z");
    static readonly (double X, double Y, double R)[] Specks = [(34, 36, 5), (62, 30, 4), (68, 52, 6), (40, 62, 5), (58, 74, 4), (30, 78, 3.5)];

    public BreadKnob(Slider s) { _s = s; IsHitTestVisible = false; ClipToBounds = false; s.PropertyChanged += (_, e) => { if (e.Property == Slider.ValueProperty || e.Property == Slider.MaximumProperty || e.Property == InputElement.IsPointerOverProperty) Change(); }; }

    double Level => _s.Maximum > 0 ? Math.Clamp(_s.Value / _s.Maximum, 0, 1) : 0;

    void Change()
    {
        bool b = Level > .995; if (b && !_burnt && IsEffectivelyVisible && Fx.On) { _since = Environment.TickCount64; Avalonia.Threading.DispatcherTimer.Run(() => { InvalidateVisual(); return Environment.TickCount64 - _since < Puff && _burnt && IsEffectivelyVisible; }, TimeSpan.FromMilliseconds(40)); }
        _burnt = b; InvalidateVisual();
    }

    public override void Render(DrawingContext c)
    {
        double x = Level, size = Size * (_s.IsPointerOver ? 1.12 : 1), k = size / 100, cx = 10 + x * (Bounds.Width - 20), cy = Bounds.Height / 2, age = Environment.TickCount64 - _since;
        if (x > .995 && age < Puff)
            for (int i = 0; i < 4; i++)
            {
                double p = (age - i * 330) / 1500.0; if (p is <= 0 or >= 1) continue; double r = 2.5 + p * 5;
                c.DrawEllipse(new SolidColorBrush(Color.FromArgb((byte)(120 * (1 - p)), 190, 184, 178)), null, new Point(cx + Math.Sin(p * 5 + i * 2) * 4 + (i - 1.5) * 2, cy - size / 2 - p * 24), r, r);
            }
        var crumb = Themes.ToastAt(x); var crust = Themes.Mix(Themes.ToastAt(Math.Min(1, x + .3)), Color.Parse("#8A4E1E"), x < .85 ? .55 : .2);
        using var _ = c.PushTransform(Matrix.CreateTranslation(-50, -50) * Matrix.CreateScale(k, k) * Matrix.CreateTranslation(cx, cy));
        // Embers round the edge keep a black slice visible on a dark bar.
        c.DrawGeometry(new SolidColorBrush(crust), x > .9 ? new Pen(new SolidColorBrush(Color.Parse("#FF7A2F"), Math.Min(1, (x - .9) * 10)), 7) : null, Slice);
        using var __ = c.PushTransform(Matrix.CreateTranslation(-50, -51) * Matrix.CreateScale(.8, .8) * Matrix.CreateTranslation(50, 51));
        // Toast browns from the edges in.
        c.DrawGeometry(new RadialGradientBrush { GradientStops = { new(Themes.ToastAt(Math.Max(0, x - .12)), 0), new(crumb, .6), new(Themes.ToastAt(Math.Min(1, x + .1)), 1) } }, null, Slice);
        if (x > .55) { var s = new SolidColorBrush(Color.Parse(x > .97 ? "#FF8A3C" : "#1E1512"), Math.Min(.8, (x - .55) * 2)); foreach (var p in Specks) c.DrawEllipse(s, null, new Point(p.X, p.Y), p.R, p.R); }
    }
}

public sealed class SeekBar : Control
{
    public double Duration, Position, Cached, A = -1, B = -1;
    public List<Chapter> Chapters = [];
    public string Style2 = "line"; public bool Playing, Heat; IBrush? _heat; double _heatW; ThemeDef? _heatOf;
    public event Action<double>? Seek; public event Action<double?>? Hover;
    bool _over, _drag; double _dragT, _grow; long _last;

    static readonly StyledProperty<IBrush?> AccentP = AvaloniaProperty.Register<SeekBar, IBrush?>("Accent"), TextP = AvaloniaProperty.Register<SeekBar, IBrush?>("Text");
    public SeekBar()
    {
        Height = 26; Cursor = new Cursor(StandardCursorType.Hand); ClipToBounds = false;
        this.Res(AccentP, "TAccent"); this.Res(TextP, "TText");
        Avalonia.Automation.AutomationProperties.SetName(this, "Position");
    }

    double At(PointerEventArgs e) => Math.Clamp(e.GetPosition(this).X / Math.Max(1, Bounds.Width), 0, 1) * Duration;
    protected override void OnPointerPressed(PointerPressedEventArgs e) { if (Duration <= 0 || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return; _drag = true; _dragT = At(e); e.Pointer.Capture(this); Seek?.Invoke(_dragT); InvalidateVisual(); e.Handled = true; }
    protected override void OnPointerMoved(PointerEventArgs e)
    {
        if (Duration <= 0) return; var t = At(e); Hover?.Invoke(t);
        if (_drag) { _dragT = t; if (Environment.TickCount64 - _last > 90) { _last = Environment.TickCount64; Seek?.Invoke(t); } InvalidateVisual(); }
    }
    protected override void OnPointerReleased(PointerReleasedEventArgs e) { if (_drag) { _drag = false; Position = _dragT; Seek?.Invoke(_dragT); e.Pointer.Capture(null); } InvalidateVisual(); }
    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e) => _drag = false;
    protected override void OnPointerEntered(PointerEventArgs e) { _over = true; InvalidateVisual(); }
    protected override void OnPointerExited(PointerEventArgs e) { _over = false; Hover?.Invoke(null); InvalidateVisual(); }

    static readonly IBrush Crust = new LinearGradientBrush { StartPoint = new(0, 0, RelativeUnit.Relative), EndPoint = new(0, 1, RelativeUnit.Relative), GradientStops = { new(Color.Parse("#E0A052"), 0), new(Color.Parse("#C27A31"), .45), new(Color.Parse("#8F4C18"), 1) } }.ToImmutable();
    static readonly IBrush Score = new Avalonia.Media.Immutable.ImmutableSolidColorBrush(Color.Parse("#F6DDAA"));
    (StreamGeometry Shape, IBrush Dough, double X, double R)? _loaf;

    /// <summary>A baguette that forms as the video plays: soft dough at the front that rises and browns behind it, with a baker's cuts once it is crust.</summary>
    void Loaf(DrawingContext c, double x, double y, double r)
    {
        if (x < 2) return;
        double soft = Math.Min(70, x * .6), from = x - soft;
        // Up to .5 px of change is invisible, so the shape is kept while the video creeps along.
        if (_loaf is not { } l || Math.Abs(l.X - x) > .5 || Math.Abs(l.R - r) > .05)
        {
            double H(double i) => r * Math.Min(Math.Sqrt(Math.Clamp(1 - Math.Pow(1 - Math.Min(1, i / (r * 1.6)), 2), 0, 1)), i <= from ? 1 : .34 + .66 * (1 + Math.Cos(Math.PI * (i - from) / soft)) / 2) * Math.Min(1, Math.Sqrt(Math.Max(0, x - i) / 2.5));
            var g = new StreamGeometry();
            using (var k = g.Open())
            {
                k.BeginFigure(new(0, 0), true); double step = Math.Max(1.5, x / 400);
                for (double i = 0; i < x; i += i < r * 2 || i > from - step ? 1.5 : step) k.LineTo(new(i, -H(i)));
                k.LineTo(new(x, 0)); for (double i = x; i > 0; i -= i < r * 2 || i > from ? 1.5 : step) k.LineTo(new(i, H(i))); k.EndFigure(true);
            }
            var b = new LinearGradientBrush { StartPoint = new(from, 0, RelativeUnit.Absolute), EndPoint = new(x, 0, RelativeUnit.Absolute), GradientStops = { new(Color.FromArgb(0, 0xE3, 0xB4, 0x6C), 0), new(Color.Parse("#E9C587"), .5), new(Themes.Dough, 1) } };
            _loaf = l = (g, b.ToImmutable(), x, r);
        }
        using (c.PushTransform(Matrix.CreateTranslation(0, y)))
        {
            c.DrawGeometry(Crust, null, l.Shape); c.DrawGeometry(l.Dough, null, l.Shape);
            var cut = new Pen(Score, 2.4, lineCap: PenLineCap.Round);
            for (double i = 18; i < from; i += 24) using (c.PushOpacity(Math.Clamp((from - i) / 24, 0, 1) * .9)) c.DrawLine(cut, new(i - 4, r * .42), new(i + 5, -r * .5));
        }
    }

    public override void Render(DrawingContext c)
    {
        double w = Bounds.Width, y = Bounds.Height / 2;
        c.FillRectangle(Brushes.Transparent, new Rect(Bounds.Size));
        double goal = _over || _drag ? 1 : 0;
        bool move = Fx.On && Math.Abs(goal - _grow) > .02;
        _grow = Fx.On ? _grow + (goal - _grow) * .28 : goal;
        double h = Style2 == "thick" ? 10 + 4 * _grow : Style2 == "bread" ? 14 + 3 * _grow : 4 + 3 * _grow, r = h / 2;
        double X(double t) => Duration > 0 ? Math.Clamp(t / Duration, 0, 1) * w : 0;
        var ac = GetValue(AccentP); var tx = GetValue(TextP);
        double x = X(_drag ? _dragT : Position);
        bool wave = Style2 == "wave" && Duration > 0;
        var tip = ac;
        bool bread = Style2 == "bread";
        if (Heat && !bread)
        {
            if (_heat == null || _heatW != w || _heatOf != Themes.Current) (_heat, _heatW, _heatOf) = (Themes.HeatBrush(w), w, Themes.Current);
            ac = _heat; tip = new Avalonia.Media.Immutable.ImmutableSolidColorBrush(Themes.HeatAt(w > 0 ? x / w : 0));
        }
        double full = r; if (bread) r = 2 + _grow; double rh = bread ? r * 2 : h; // the empty part of a bread bar is only a thin line
        using (c.PushOpacity(.22)) c.DrawRectangle(tx, null, new Rect(wave ? x : 0, y - r, Math.Max(0, w - (wave ? x : 0)), rh), r, r);
        if (Cached > Position) using (c.PushOpacity(.25)) c.DrawRectangle(tx, null, new Rect(x, y - r, Math.Max(0, X(Cached) - x), rh), r, r);
        r = full;
        if (wave)
        {
            double amp = Playing ? 4.5 : 1.5, ph = Fx.On && Playing ? Environment.TickCount64 / 260.0 : 0;
            var g = new StreamGeometry();
            using (var k = g.Open()) { k.BeginFigure(new Point(0, y + Math.Sin(-ph) * amp * 0), false); for (double i = 2; i <= x; i += 3) k.LineTo(new Point(i, y + Math.Sin(i / 9 - ph) * amp * Math.Min(1, Math.Min(i, x - i) / 14))); k.EndFigure(false); }
            c.DrawGeometry(null, new Pen(ac, 3.5 + _grow, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round), g);
            move |= Fx.On && Playing;
        }
        else if (bread) Loaf(c, x, y, r);
        else
        {
            // The glow around a hot wire
            if (Heat && x > 1) { using (c.PushOpacity(.10)) c.DrawRectangle(ac, null, new Rect(-4, y - r - 4, x + 8, h + 8), r + 4, r + 4); using (c.PushOpacity(.18)) c.DrawRectangle(ac, null, new Rect(-2, y - r - 2, x + 4, h + 4), r + 2, r + 2); }
            c.DrawRectangle(ac, null, new Rect(0, y - r, x, h), r, r);
        }
        if (A >= 0) c.DrawRectangle(tx, null, new Rect(X(A) - 1, y - 9, 2, 18));
        if (B >= 0) c.DrawRectangle(tx, null, new Rect(X(B) - 1, y - 9, 2, 18));
        if (Chapters.Count is > 1 and < 200) foreach (var ch in Chapters.Where(q => q.Time > 1)) using (c.PushOpacity(.75)) c.DrawRectangle(tx, null, new Rect(X(ch.Time) - 1, y - r - 1, 2, h + 2));
        double knob = Duration > 0 ? (Style2 == "line" ? 7 * _grow : Style2 == "wave" ? 6 + 2 * _grow : 0) : 0;
        if (knob > .5) c.DrawEllipse(tip, null, new Point(Math.Clamp(x, knob, Math.Max(knob, w - knob)), y), knob, knob);
        if (move) TopLevel.GetTopLevel(this)?.RequestAnimationFrame(_ => InvalidateVisual());
    }
}
