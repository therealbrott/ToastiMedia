using System.Collections.Specialized;
using Avalonia;
using Avalonia.Animation.Easings;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Threading;

namespace ToastiMedia;

/// <summary>The player window. This part builds the layout; Actions holds behaviour, Link holds the phone remote.</summary>
public sealed partial class MainWindow : Window
{
    public readonly Settings S;
    public readonly Player P;
    public readonly Playlist List = new();
    readonly VideoView _video;
    readonly SeekBar _seek = new();
    readonly Border _webBack = new Border { IsVisible = false }.Res(Border.BackgroundProperty, "TBg");
    readonly Border _top, _bar, _side, _hover, _sheetBox;
    readonly Panel _root, _idle, _sheet, _stage;
    readonly StackPanel _toasts = new() { Spacing = 8, HorizontalAlignment = HorizontalAlignment.Center, IsHitTestVisible = false };
    readonly TextBlock _title = new() { TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false };
    readonly TextBlock _time = Ui.Text("0:00", "num"), _dur = Ui.Text("0:00", "num", "muted"), _hoverText = Ui.Text("", "num"), _count = Ui.Text("", "muted");
    readonly Image _hoverImg = new() { Width = 208, Height = 117, Stretch = Stretch.Uniform };
    readonly Button _play, _volBtn, _fullBtn, _loopBtn, _shufBtn, _ccBtn, _audBtn, _spdBtn, _shotBtn, _backBtn, _fwdBtn, _listBtn, _addonBtn, _webBtn, _downBtn, _pinBtn, _updBtn, _gearBtn;
    Panel _volBox = null!; BreadKnob _slice = null!;
    readonly Slider _vol = new() { Minimum = 0, Width = 96, VerticalAlignment = VerticalAlignment.Center, Focusable = false };
    readonly ListBox _items = new() { SelectionMode = SelectionMode.Multiple };
    readonly TextBox _filter = new() { PlaceholderText = "Filter playlist" };
    readonly StackPanel _recent = new() { Spacing = 2 };
    readonly StackPanel _timeBox; readonly LayoutTransformControl _scaler; readonly Panel _shell;
    readonly ToastMark _mark = new() { Width = 116, Height = 116 };
    readonly ProgressBar _busy = new() { IsIndeterminate = true, Width = 160, IsVisible = false, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
    readonly DispatcherTimer _tick = new() { Interval = TimeSpan.FromMilliseconds(100) }, _saver = new() { Interval = TimeSpan.FromMilliseconds(600) };
    readonly Thumbnails _thumbs = new();
    readonly Captions _caps = new();
    public readonly Torrents Tor; DownloadsPanel? _downs;
    AddonsPanel? _addons; SettingsPanel? _settings;

    public MainWindow(Settings s)
    {
        S = s;
        if (!s.RememberSpeed) s.Speed = 1;
        s.SubDelay = s.AudioDelay = 0;
        P = new Player(s); Tor = new Torrents(s);
        Title = "ToastiMedia"; Width = s.WinW; Height = s.WinH; MinWidth = 400; MinHeight = 300;
        ExtendClientAreaToDecorationsHint = true; ExtendClientAreaTitleBarHeightHint = -1; WindowDecorations = WindowDecorations.BorderOnly;
        try { using var ico = typeof(App).Assembly.GetManifestResourceStream("toast.ico"); if (ico != null) Icon = new WindowIcon(ico); } catch { }
        DragDrop.SetAllowDrop(this, true);

        _video = new VideoView(P.Mpv);
        _play = Ui.Icon(Icons.Play, "Play or pause", () => Do("play"), 26).Cls("play");
        _volBtn = Ui.Icon(Icons.Vol, "Mute", () => Do("mute"));
        _fullBtn = Ui.Icon(Icons.Full, "Full screen", () => Do("fullscreen"));
        _loopBtn = Ui.Icon(Icons.Loop, "Loop", () => Do("loop"));
        _shufBtn = Ui.Icon(Icons.Shuffle, "Shuffle", () => Do("shuffle"));
        _ccBtn = Ui.Icon(Icons.Cc, "Subtitles", () => { }); Drop(_ccBtn, SubsMenu);
        _audBtn = Ui.Icon(Icons.Audio, "Audio", () => { }); Drop(_audBtn, AudioMenu);
        _spdBtn = Ui.Icon(Icons.Play, "Speed and sleep timer", () => { }).Cls("wide"); _spdBtn.Content = "1x"; Drop(_spdBtn, SpeedMenu);
        _shotBtn = Ui.Icon(Icons.Camera, "Take screenshot", () => Do("screenshot"));
        _backBtn = Ui.Icon(Icons.Back, "Skip back", () => Do("back"));
        _fwdBtn = Ui.Icon(Icons.Fwd, "Skip forward", () => Do("forward"));
        _listBtn = Ui.Icon(Icons.List, "Playlist", () => Do("playlist"));
        _addonBtn = Ui.Icon(Icons.Grid, "Addons", () => Do("addons"));
        _webBtn = Ui.Icon(Icons.Globe, "Mini browser", () => Do("browser"));
        _downBtn = Ui.Icon(Icons.Down, "Downloads", () => Do("downloads"));
        _pinBtn = Ui.Icon(Icons.Pin, "Keep on top", () => Do("ontop"), 16);
        _vol.ValueChanged += (_, _) => VolColour();
        _vol.ValueChanged += (_, e) => { if (Math.Abs(S.Volume - e.NewValue) > .4) SetVolume(e.NewValue, false); };
        Avalonia.Automation.AutomationProperties.SetName(_vol, "Volume");

        _updBtn = Ui.Btn("", UpdateNow, true); _updBtn.IsVisible = false; _updBtn.Padding = new(10, 3); _updBtn.Margin = new(0, 4, 8, 0); _updBtn.FontSize = 12.5;

        // Title strip
        Button Cap(string i, string tip, Action a, string? cls = null) { var b = Ui.Icon(i, tip, a, 13).Cls("caption"); if (cls != null) b.Classes.Add(cls); ToolTip.SetPlacement(b, PlacementMode.Bottom); return b; }
        var caps = Ui.Line(0, _updBtn, _pinBtn.Cls("caption"), _gearBtn = Cap(Icons.Gear, "Settings", () => Do("settings")), Cap(Icons.Min, "Minimize", MinimizeOrTray),
            Cap(Icons.Max, "Maximize", () => WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized), Cap(Icons.Close, "Close", Close, "close"));
        caps.VerticalAlignment = VerticalAlignment.Top;
        var tg = new Grid { ColumnDefinitions = new("Auto,*,Auto"), Children = { new ToastMark { Width = 18, Height = 18, Margin = new(14, 0, 10, 0), IsHitTestVisible = false }, _title.At(1), caps.At(2) } };
        _top = new Border { Child = tg, VerticalAlignment = VerticalAlignment.Top, MinHeight = 36, Padding = new(0, 0, 0, 14) }.Res(Border.BackgroundProperty, "TScrimDown");
        _top.PointerPressed += (_, e) => { if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) { if (e.ClickCount == 2) WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized; else BeginMoveDrag(e); } };

        // Transport bar
        _dur.Cursor = new Cursor(StandardCursorType.Hand);
        _dur.PointerPressed += (_, e) => { S.ShowRemaining = !S.ShowRemaining; Save(); e.Handled = true; };
        // Standard player order: sound and time on the left, playback dead centre, everything else on the right.
        _timeBox = Ui.Line(5, _time, Ui.Text("/", "muted"), _dur); _timeBox.Margin = new(10, 0, 0, 0);
        _slice = new BreadKnob(_vol); _volBox = new Panel { Children = { _vol, _slice } };
        var left = Ui.Line(2, _volBtn, _volBox, _timeBox);
        var mid2 = Ui.Line(4, _shufBtn, Ui.Icon(Icons.Prev, "Previous", () => Do("previous")), _backBtn, _play, _fwdBtn, Ui.Icon(Icons.Next, "Next", () => Do("next")), _loopBtn);
        var right = Ui.Line(2, _ccBtn, _audBtn, _spdBtn, _shotBtn, _addonBtn, _downBtn, _webBtn, _listBtn, _fullBtn); right.HorizontalAlignment = HorizontalAlignment.Right;
        var ctl = new Grid { ColumnDefinitions = new("*,Auto,*"), Children = { left, mid2.At(1), right.At(2) } };
        _bar = new Border { Child = Ui.Stack(4, _seek, ctl), VerticalAlignment = VerticalAlignment.Bottom };
        _bar.PointerPressed += (_, e) => e.Handled = true;

        _hover = new Border { Child = Ui.Stack(5, _hoverImg, _hoverText), Padding = new(6), IsVisible = false, IsHitTestVisible = false, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Bottom }.Cls("panel");
        _hoverText.HorizontalAlignment = HorizontalAlignment.Center; _hoverText.TextAlignment = TextAlignment.Center;

        // Playlist
        _items.ItemsSource = List.Items;
        _items.ItemTemplate = new FuncDataTemplate<MediaItem>((m, _) => m == null ? null : ItemView(m), false);
        _items.DoubleTapped += (_, _) => { if (_items.SelectedItem is MediaItem m) Play(m); };
        _items.KeyDown += ListKeys;
        _items.ContextMenu = ListMenu();
        _filter.TextChanged += (_, _) => Refilter();
        var addBtn = Ui.Icon(Icons.Plus, "Add files", () => Do("open")); var foldBtn = Ui.Icon(Icons.Folder, "Add folder", () => Do("openfolder"));
        var head = new Grid { ColumnDefinitions = new("*,Auto"), Margin = new(16, 10, 8, 6), Children = { Ui.Line(10, Ui.Text("Playlist", "h2"), _count), Ui.Line(0, addBtn, foldBtn, Ui.Icon(Icons.Save, "Save playlist", () => Do("savelist")), Ui.Icon(Icons.Trash, "Clear playlist", ClearList), Ui.Icon(Icons.Close, "Close playlist", () => Do("playlist"), 14)).At(1) } };
        var listGrid = new Grid { RowDefinitions = new("Auto,Auto,*"), Children = { head, new Border { Child = _filter, Margin = new(12, 0, 12, 8) }.At(0, 1), _items.At(0, 2) } };
        _side = new Border { Child = listGrid, Width = 360, HorizontalAlignment = HorizontalAlignment.Right, ClipToBounds = true }.Cls("panel");
        _side.PointerPressed += (_, e) => e.Handled = true;

        // Idle screen
        _mark.RenderTransformOrigin = RelativePoint.Center;
        var drop = Ui.Text("Drop something in", "h1"); drop.HorizontalAlignment = HorizontalAlignment.Center;
        var sub = Ui.Text("Videos, music, folders, playlists, subtitles or a link.", "muted"); sub.HorizontalAlignment = HorizontalAlignment.Center;
        var acts = Ui.Line(8, Ui.Btn("Open files", () => Do("open"), true), Ui.Btn("Open folder", () => Do("openfolder")), Ui.Btn("Open link", () => Do("openurl")), Ui.Btn("YouTube", () => OpenWeb("https://www.youtube.com/"))); acts.HorizontalAlignment = HorizontalAlignment.Center; acts.Margin = new(0, 12, 0, 0);
        var mid = Ui.Stack(8, _mark, drop, sub, acts, _recent); _recent.Margin = new(0, 20, 0, 0); _recent.Width = 420;
        mid.HorizontalAlignment = HorizontalAlignment.Center; mid.VerticalAlignment = VerticalAlignment.Center; mid.Margin = new(16, 40, 16, 110);
        _idle = new Panel { Children = { mid } }.Res(Panel.BackgroundProperty, "TBg");

        // Sheet: settings and addons
        _sheetBox = new Border { MaxWidth = 1080, MaxHeight = 800, Margin = new(28, 44, 28, 28), ClipToBounds = true }.Cls("panel");
        _sheetBox.PointerPressed += (_, e) => e.Handled = true;
        _sheet = new Panel { Background = new SolidColorBrush(Color.FromArgb(120, 0, 0, 0)), Children = { _sheetBox } };
        _sheet.PointerPressed += (_, e) => { CloseSheet(); e.Handled = true; };

        // The video paints outside Avalonia's own drawing, so it can't be clicked by itself. This panel takes its clicks.
        _stage = new Panel { Background = Brushes.Transparent, Children = { _video } };
        _root = new Panel { Children = { _stage, _idle, _busy, _bar, _hover, _webBack, _toasts, _side, _sheet, _top } };
        _scaler = new LayoutTransformControl { Child = _root }; _shell = new Panel { Children = { _scaler } }; Content = _shell;
        Fx.On = false; Fx.Show(_side, false, "translateX(60px)"); Fx.Show(_sheet, false, "translateY(24px)"); Fx.Show(_top, true, "translateY(-24px)"); Fx.Show(_bar, true, "translateY(40px)"); Fx.Show(_idle, true);

        _title.Own(); Wire(); BuildActions(); ApplyLook(); FillRecent();
        List.Items.CollectionChanged += (_, _) => { _listVersion++; UpdateCount(); };
        UpdateCount(); Place();
    }

    Control ItemView(MediaItem m)
    {
        var t = new TextBlock { Text = m.Title, TextTrimming = TextTrimming.CharacterEllipsis }.Own();
        var f = new TextBlock { Text = m.Folder, FontSize = 12, TextTrimming = TextTrimming.CharacterEllipsis }.Cls("muted").Own();
        var dot = new Border { Width = 3, CornerRadius = new(2), Margin = new(0, 2, 10, 2), IsVisible = m.Playing }.Res(Border.BackgroundProperty, "TAccent");
        m.PropertyChanged += (_, _) => Dispatcher.UIThread.Post(() => { dot.IsVisible = m.Playing; t.FontWeight = m.Playing ? FontWeight.SemiBold : FontWeight.Normal; });
        t.FontWeight = m.Playing ? FontWeight.SemiBold : FontWeight.Normal;
        var g = new Grid { ColumnDefinitions = new("Auto,*"), Background = Brushes.Transparent, Children = { dot, Ui.Stack(1, t, f).At(1) } };
        ToolTip.SetTip(g, m.Path); return g;
    }

    /// <summary>Attaches a menu that is rebuilt each time it opens, so it always shows the current tracks.</summary>
    void Drop(Button b, Func<Flyout, Control> build)
    {
        var f = new Flyout { Placement = PlacementMode.Top };
        f.Opening += (_, _) => f.Content = new ScrollViewer { Content = build(f), MaxHeight = 430, Width = 290, FlowDirection = L.Flow };
        b.Flyout = f;
    }

    static Control Head(string t) { var x = Ui.Text(t, "h2"); x.FontSize = 14; x.Margin = new(12, 6, 0, 4); return x; }

    Control Nudge(string label, Func<string> val, Action<int> go)
    {
        var v = Ui.Text(val(), "num").Ltr(); v.Width = 64; v.TextAlignment = TextAlignment.Center;
        Button B(string t, int d) { var b = Ui.Btn(t, () => { go(d); v.Text = val(); }); b.Padding = new(11, 4); return b; }
        var l = Ui.Text(label); l.Margin = new(12, 0, 0, 0);
        return new Grid { ColumnDefinitions = new("*,Auto"), Margin = new(0, 4, 4, 4), Children = { l, Ui.Line(2, B("−", -1), v, B("+", 1)).At(1) } };
    }

    Control SubsMenu(Flyout f)
    {
        var p = Ui.Stack(1, Head("Subtitles")); var tr = P.Tracks().Where(t => t.Type == "sub").ToList();
        p.Children.Add(Ui.Row("Off", !S.SubsOn || !tr.Any(t => t.Selected), () => { S.SubsOn = false; Save(); f.Hide(); }));
        foreach (var t in tr) p.Children.Add(Ui.Row(IsCaption(t) ? "Auto captions" : t.Label, S.SubsOn && t.Selected, () => { PickSub(t.Id.ToString()); f.Hide(); }));
        p.Children.Add(Ui.Row("Add subtitle file…", false, () => { f.Hide(); Do("addsub"); }));
        if (List.Current?.AddonId != null) p.Children.Add(Ui.Row("Find online subtitles", false, () => { f.Hide(); _ = OnlineSubs(); }));
        if (S.Captions && !P.Idle) p.Children.Add(Ui.Row(_caps.Running ? "Stop auto captions" : "Make auto captions", false, () => { f.Hide(); if (_caps.Running) { _caps.Stop(); Toast("Auto captions stopped"); } else StartCaptions(); }));
        p.Children.Add(Nudge("Delay", () => $"{S.SubDelay:0.0} s", d => { S.SubDelay = Math.Round(S.SubDelay + d * .1, 1); Save(); }));
        p.Children.Add(Nudge("Size", () => $"{S.SubSize:0}", d => { S.SubSize = Math.Clamp(S.SubSize + d * 2, 12, 120); Save(); }));
        return p;
    }

    Control AudioMenu(Flyout f)
    {
        var p = Ui.Stack(1, Head("Audio track"));
        var tr = P.Tracks().Where(t => t.Type == "audio").ToList();
        if (tr.Count == 0) { var n = Ui.Text("No audio in this file", "muted"); n.Margin = new(12, 6); p.Children.Add(n); }
        foreach (var t in tr) p.Children.Add(Ui.Row(t.Label, t.Selected, () => { P.Mpv.Set("aid", t.Id.ToString()); f.Hide(); }));
        p.Children.Add(Nudge("Delay", () => $"{S.AudioDelay:0.00} s", d => { S.AudioDelay = Math.Round(S.AudioDelay + d * .05, 2); Save(); }));
        p.Children.Add(Ui.Row("Even out loudness", S.Normalize, () => { S.Normalize = !S.Normalize; Save(); f.Hide(); Toast(S.Normalize ? "Loudness evened out" : "Original loudness"); }));
        return p;
    }

    Control SpeedMenu(Flyout f)
    {
        var p = Ui.Stack(1, Head("Speed"));
        foreach (var v in new[] { .25, .5, .75, 1, 1.25, 1.5, 1.75, 2, 3 }) p.Children.Add(Ui.Row(v == 1 ? "Normal" : v + "x", Math.Abs(S.Speed - v) < .01, () => { SetSpeed(v); f.Hide(); }));
        p.Children.Add(Head("Sleep timer: " + SleepText));
        if (SleepText != "off") p.Children.Add(Ui.Row("Turn off", false, () => { SetSleep(0); f.Hide(); }));
        foreach (var m in new[] { 15, 30, 60, 90 }) p.Children.Add(Ui.Row($"Pause in {m} minutes", false, () => { SetSleep(m); f.Hide(); }));
        p.Children.Add(Ui.Row("Stop after this file", _sleepAtEnd, () => { SetSleep(0, true); f.Hide(); }));
        return p;
    }

    ContextMenu ListMenu()
    {
        MenuItem M(string h, Action a) { var i = new MenuItem { Header = h }; i.Click += (_, _) => a(); return i; }
        return new ContextMenu
        {
            Items = { M("Play", () => { if (_items.SelectedItem is MediaItem m) Play(m); }), M("Move up", () => MoveItems(-1)), M("Move down", () => MoveItems(1)), M("Remove", RemoveItems), new Separator(),
                M("Sort by name", () => Sort(i => i.Title)), M("Sort by folder", () => Sort(i => i.Path)), M("Show in folder", ShowInFolder) }
        };
    }

    /// <summary>A message that pops up from the bottom edge like toast from a toaster.</summary>
    public void Toast(string text)
    {
        if (!S.ToastMessages) return;
        if (!Dispatcher.UIThread.CheckAccess()) { Dispatcher.UIThread.Post(() => Toast(text)); return; }
        while (_toasts.Children.Count > 2) _toasts.Children.RemoveAt(0);
        // A repeated nudge (volume, speed) updates the message in place instead of stacking.
        string key = new(text.TakeWhile(c => !char.IsDigit(c)).ToArray());
        var old = _toasts.Children.OfType<Border>().FirstOrDefault(b => (string?)b.Tag == key);
        Border box;
        if (old != null) { ((TextBlock)old.Child!).Text = text; box = old; }
        else
        {
            box = new Border { Tag = key, Padding = new(18, 9), HorizontalAlignment = HorizontalAlignment.Center, Child = new TextBlock { Text = text, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap, MaxWidth = 520 } }.Cls("panel");
            box.Res(Border.BackgroundProperty, "TSurface");
            _toasts.Children.Add(box); Fx.Show(box, true, S.ToastSide == "top" ? "translateY(-40px)" : "translateY(46px)", 320, new BackEaseOut());
        }
        int stamp = Environment.TickCount; box.DataContext = stamp;
        DispatcherTimer.RunOnce(() => { if (box.DataContext is int n && n == stamp) { Fx.Show(box, false, "translateY(30px)", 180); DispatcherTimer.RunOnce(() => _toasts.Children.Remove(box), Fx.Ms(200)); } }, TimeSpan.FromSeconds(Math.Clamp(text.Length / 16.0, 1.4, 5)));
    }

    public void ApplyLook()
    {
        // Seek and play controls stay left to right in every language, as on other players.
        _sheetBox.FlowDirection = _side.FlowDirection = _idle.FlowDirection = _toasts.FlowDirection = _items.ContextMenu!.FlowDirection = L.Flow;
        Fx.On = S.Animations; Fx.Speed = S.AnimSpeed; Classes.Set("anim", S.Animations);
        bool fl = S.BarLayout == "floating";
        _bar.Margin = fl ? new(20, 0, 20, 18) : default; _bar.MaxWidth = fl ? 940 : double.PositiveInfinity;
        _bar.Padding = fl ? new(16, 8, 16, 10) : new(18, 26, 18, 12);
        _bar.Classes.Set("panel", fl);
        if (fl) { _bar.ClearValue(Border.BackgroundProperty); } else _bar.Res(Border.BackgroundProperty, "TScrimUp");
        if (!fl) { _bar.BorderThickness = default; } else _bar.ClearValue(Border.BorderThicknessProperty);
        _side.Margin = new(0, 44, 12, fl ? 124 : 112);
        _toasts.VerticalAlignment = S.ToastSide == "top" ? VerticalAlignment.Top : VerticalAlignment.Bottom; _toasts.Margin = S.ToastSide == "top" ? new(20, 56, 20, 0) : new(20, 0, 20, 126);
        _seek.Style2 = S.SeekStyle; _seek.Heat = S.Heat; _seek.InvalidateVisual();
        _scaler.LayoutTransform = Math.Abs(S.UiScale - 1) < .01 ? null : new ScaleTransform(S.UiScale, S.UiScale);
        Topmost = S.OnTop || _mini; _pinBtn.Classes.Set("on", S.OnTop);
        _vol.Maximum = Math.Max(100, S.VolumeMax); _vol.Value = S.Volume;
        _tick.Interval = TimeSpan.FromMilliseconds(S.Quality == "potato" ? 250 : 100);
        _slice.IsVisible = S.VolumeBread ?? Themes.Bread; var fill = S.Heat || Themes.Bread ? Themes.HeatBrush(_vol.Width) : new SolidColorBrush(Color.Parse(Themes.Current.Text));
        foreach (var k in new[] { "SliderTrackValueFill", "SliderTrackValueFillPointerOver", "SliderTrackValueFillPressed" }) _vol.Resources[k] = fill;
        VolColour();
        FrameColour(); Reflow();
    }

    /// <summary>The volume handle takes the colour the bar has reached.</summary>
    void VolColour()
    {
        var c = _slice.IsVisible ? Colors.Transparent : S.Heat || Themes.Bread ? Themes.HeatAt(_vol.Value / Math.Max(1, _vol.Maximum)) : Color.Parse(Themes.Current.Text); if (_vol.Resources.TryGetValue("SliderThumbBackground", out var o) && o is SolidColorBrush b && b.Color == c) return;
        var ink = new SolidColorBrush(c); foreach (var k in new[] { "SliderThumbBackground", "SliderThumbBackgroundPointerOver", "SliderThumbBackgroundPressed" }) _vol.Resources[k] = ink;
    }

    /// <summary>Drops the least important buttons first as the window narrows.</summary>
    void Reflow()
    {
        double w = Bounds.Width / Math.Max(.5, S.UiScale); if (w < 1) w = S.WinW; if (S.BarLayout == "floating") w = Math.Min(w - 70, 900);
        // Both sides get the same room, so the play button never leaves the middle.
        _backBtn.IsVisible = _fwdBtn.IsVisible = S.ShowSkip && w > 560; _shufBtn.IsVisible = _loopBtn.IsVisible = w > 700;
        double room = (w - 40 - 152 - (_backBtn.IsVisible ? 88 : 0) - (_shufBtn.IsVisible ? 88 : 0)) / 2, l = room, r = room;
        void Fit(ref double left, Control c, double need, bool want = true) { c.IsVisible = want && left >= need; if (c.IsVisible) left -= need; }
        Fit(ref l, _timeBox, _time.Text?.Length > 5 || _dur.Text?.Length > 5 ? 142 : 100); Fit(ref l, _volBtn, 42); Fit(ref l, _volBox, 100);
        Fit(ref r, _fullBtn, 40); Fit(ref r, _listBtn, 42); Fit(ref r, _ccBtn, 42); Fit(ref r, _audBtn, 42); Fit(ref r, _spdBtn, 50, S.ShowSpeed); Fit(ref r, _webBtn, 42); Fit(ref r, _downBtn, 42); Fit(ref r, _addonBtn, 42); Fit(ref r, _shotBtn, 42, S.ShowShot);
        _pinBtn.IsVisible = _gearBtn.IsVisible = !_mini;
        LayWeb();
        _side.Width = Math.Min(360, Math.Max(260, w - 24));
        _recent.IsVisible = _recent.Children.Count > 0 && Bounds.Height > 560 && w > 480;
    }
}
