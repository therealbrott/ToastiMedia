using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Threading;

namespace ToastiMedia;

/// <summary>Settings. Each section is a function that builds rows; changes apply as they are made.</summary>
public sealed class SettingsPanel : UserControl
{
    readonly MainWindow _w; Settings S => _w.S;
    readonly StackPanel _nav = new() { Spacing = 2 }, _page = new() { Spacing = 4, Margin = new(26, 20, 26, 30) };
    readonly ScrollViewer _scroll; readonly TextBox _find = new() { PlaceholderText = "Search settings" };
    readonly (string Name, Action Build)[] _sections; string _cur = "Basics"; bool _busy, _adv;
    Act? _capture; Button? _captureBtn;

    public SettingsPanel(MainWindow w)
    {
        _w = w;
        _sections = [("Basics", Basics), ("Look", Look), ("Playback", Playback), ("Video", Video), ("Audio", Audio), ("Subtitles", Subs), ("Mouse", Mouse), ("Shortcuts", Shortcuts), ("Phone remote", Phone), ("Downloads", Downloads), ("Browser", Browser), ("Window and tray", Shell), ("Updates", Updates), ("Experimental", Experimental), ("App and data", Data)];
        _scroll = new ScrollViewer { Content = _page };
        _find.TextChanged += (_, _) => Build();
        var side = new Border { Width = 200, Padding = new(12, 16), Child = new Grid { RowDefinitions = new("Auto,*"), RowSpacing = 12, Children = { _find, new ScrollViewer { Content = _nav }.At(row: 1) } } }.Res(Border.BackgroundProperty, "TSurface");
        var close = Ui.Icon(Icons.Close, "Close settings", w.CloseSheet, 14); close.HorizontalAlignment = HorizontalAlignment.Right; close.VerticalAlignment = VerticalAlignment.Top; close.Margin = new(8);
        Content = new Grid { ColumnDefinitions = new("Auto,*"), Children = { side, _scroll.At(1), close.At(1) } };
        SizeChanged += (_, _) => side.Width = Bounds.Width < 640 ? 140 : 200;
        Build();
    }

    public void Go(string s) { _find.Text = ""; _cur = s; _adv |= s != "Basics"; Build(); }
    public string Current => _cur;
    public void Search(string t) => _find.Text = t;
    public void RemoteChanged() { if (_cur == "Phone remote" && string.IsNullOrEmpty(_find.Text)) Build(false); }

    void Build(bool animate = true)
    {
        if (_busy) return; _busy = true; _capture = null;
        var q = _find.Text?.Trim() ?? "";
        _nav.Children.Clear();
        foreach (var (n, _) in _sections)
        {
            if (n != "Basics" && !_adv) break; _nav.Children.Add(Ui.Row(n, q == "" && n == _cur, () => { _busy = true; _find.Text = ""; _busy = false; _cur = n; Build(); _scroll.Offset = default; }));
            if (n == "Basics") { var more = Ui.Row(_adv ? "Advanced  \u2212" : "Advanced  +", false, Advanced); more.Margin = new(0, 0, 0, 6); Avalonia.Automation.AutomationProperties.SetName(more, _adv ? "Hide advanced settings" : "Show advanced settings"); _nav.Children.Add(more); }
        }
        if (_nav.Children.FirstOrDefault(x => x.Classes.Contains("on")) is { } here) Dispatcher.UIThread.Post(() => here.BringIntoView(), DispatcherPriority.Background);
        _page.Children.Clear();
        if (q == "") { Title(_cur); _sections.First(x => x.Name == _cur).Build(); }
        else
        {
            foreach (var (n, b) in _sections.Skip(1))
            {
                int at = _page.Children.Count; b();
                for (int i = _page.Children.Count - 1; i >= at; i--) if (_page.Children[i].Tag is not string t || !t.Contains(q, StringComparison.OrdinalIgnoreCase)) _page.Children.RemoveAt(i);
                if (_page.Children.Count > at) _page.Children.Insert(at, Sub(n));
            }
            if (_page.Children.Count == 0) _page.Children.Add(Ui.Text($"No setting matches “{q}”.", "muted"));
        }
        _busy = false;
    }

    // Row builders

    void Title(string t) { var x = Ui.Text(t, "h1"); x.Margin = new(0, 0, 40, 12); _page.Children.Add(x); }
    static Control Sub(string t) { var x = Ui.Text(t, "h2"); x.Margin = new(0, 18, 0, 4); return x; }
    void Head(string t) => _page.Children.Add(Sub(t));
    void Note(string t) { var x = Ui.Text(t, "hint"); x.Margin = new(0, 2, 0, 8); x.MaxWidth = 620; x.HorizontalAlignment = HorizontalAlignment.Left; _page.Children.Add(x); }

    void Row(string label, string? hint, Control c)
    {
        var l = Ui.Stack(1, new TextBlock { Text = label, TextWrapping = TextWrapping.Wrap }); if (hint != null) l.Children.Add(Ui.Text(hint, "hint"));
        l.VerticalAlignment = VerticalAlignment.Center; l.Margin = new(0, 0, 20, 0); c.VerticalAlignment = VerticalAlignment.Center;
        Avalonia.Automation.AutomationProperties.SetName(c, L.T(label));
        _page.Children.Add(new Grid { ColumnDefinitions = new("*,Auto"), MinHeight = 46, Tag = label + " " + hint + " " + L.T(label) + " " + L.T(hint ?? ""), Children = { l, c.At(1) } });
    }

    void Toggle(string label, string? hint, Func<bool> get, Action<bool> set, bool look = false, Action? after = null)
    {
        var t = new ToggleSwitch { IsChecked = get(), OnContent = "", OffContent = "" };
        t.IsCheckedChanged += (_, _) => { set(t.IsChecked == true); _w.Save(look); after?.Invoke(); }; Row(label, hint, t);
    }

    void Range(string label, string? hint, double min, double max, double step, Func<double> get, Action<double> set, string fmt = "0", bool look = false)
    {
        var v = Ui.Text(get().ToString(fmt), "num").Ltr(); v.Width = 58; v.TextAlignment = TextAlignment.Right;
        var s = new Slider { Minimum = min, Maximum = max, SmallChange = step, LargeChange = step * 5, TickFrequency = step, IsSnapToTickEnabled = true, Width = 200, Value = get() };
        Avalonia.Automation.AutomationProperties.SetName(s, label);
        s.ValueChanged += (_, e) => { set(Math.Round(e.NewValue, 3)); v.Text = get().ToString(fmt); _w.Save(look); };
        Row(label, hint, Ui.Line(8, s, v));
    }

    void Choice<T>(string label, string? hint, (T Val, string Name)[] opts, Func<T> get, Action<T> set, bool look = false, Action? after = null)
    {
        var c = new ComboBox { Width = 210, ItemsSource = opts.Select(o => o.Name).ToList(), SelectedIndex = Array.FindIndex(opts, o => Equals(o.Val, get())) };
        c.SelectionChanged += (_, _) => { if (c.SelectedIndex < 0) return; set(opts[c.SelectedIndex].Val); _w.Save(look); after?.Invoke(); }; Row(label, hint, c);
    }

    void Input(string label, string? hint, Func<string> get, Action<string> set, string ph = "", bool look = false)
    {
        var t = new TextBox { Text = get(), PlaceholderText = ph, Width = 210 };
        void Done() { if (t.Text != get()) { set(t.Text?.Trim() ?? ""); _w.Save(look); } }
        t.LostFocus += (_, _) => Done(); t.KeyDown += (_, e) => { if (e.Key == Key.Enter) Done(); }; Row(label, hint, t);
    }

    void Buttons(string label, string? hint, params Button[] b) => Row(label, hint, Ui.Line(6, b));

    static readonly string[] Swatches = ["#F0B44C", "#FF7A2F", "#F0566B", "#C9302C", "#E77FB3", "#B38CF0", "#6AA5F2", "#3FC1C9", "#46D160", "#9CC65A", "#FFFFFF", "#000000"];
    void Colour(string label, string? hint, Func<string> get, Action<string?> set, bool look, bool reset = true)
    {
        var b = new Button { Width = 74, Height = 32, BorderThickness = new(1) }.Res(Button.BorderBrushProperty, "TMuted");
        void Paint() => b.Resources["ButtonBackground"] = b.Background = new SolidColorBrush(Color.TryParse(get(), out var c) ? c : Colors.Gray);
        Paint();
        var hex = new TextBox { Text = get(), Width = 232, MaxLength = 9 };
        var sl = new[] { ("Hue", 360.0), ("Saturation", 100.0), ("Lightness", 100.0) }.Select(x => { var s = new Slider { Maximum = x.Item2, Width = 232 }; Avalonia.Automation.AutomationProperties.SetName(s, x.Item1); return s; }).ToArray();
        bool lk = false;
        void Sync() { lk = true; if (Color.TryParse(get(), out var c)) { var h = c.ToHsl(); sl[0].Value = h.H; sl[1].Value = h.S * 100; sl[2].Value = h.L * 100; } hex.Text = get(); lk = false; }
        void Put(string? v) { set(v); Paint(); _w.Save(look); }
        foreach (var s in sl) s.ValueChanged += (_, _) => { if (lk) return; var c = HslColor.FromHsl(sl[0].Value, sl[1].Value / 100, sl[2].Value / 100).ToRgb(); Put($"#{c.R:X2}{c.G:X2}{c.B:X2}"); lk = true; hex.Text = get(); lk = false; };
        hex.TextChanged += (_, _) => { if (!lk && hex.Text is { Length: 7 } t && !t.Equals(get(), StringComparison.OrdinalIgnoreCase) && Color.TryParse(t, out _)) { Put(t.ToUpperInvariant()); } };
        var sw = new WrapPanel { Width = 240 };
        foreach (var x in Swatches) { var k = new Button { Width = 32, Height = 32, Margin = new(0, 0, 8, 8), Background = new SolidColorBrush(Color.Parse(x)) }; Avalonia.Automation.AutomationProperties.SetName(k, x); k.Click += (_, _) => { Put(x); Sync(); }; sw.Children.Add(k); }
        var p = Ui.Stack(4, sw, Ui.Text("Hue", "hint"), sl[0], Ui.Text("Saturation", "hint"), sl[1], Ui.Text("Lightness", "hint"), sl[2], hex);
        if (reset) p.Children.Add(Ui.Btn("Use theme colour", () => { Put(null); Sync(); })); p.Margin = new(6);
        var f = new Flyout { Content = p, Placement = PlacementMode.Left }; f.Opening += (_, _) => Sync(); b.Flyout = f; Row(label, hint, b);
    }

    static (string, string)[] O(params string[] a) => a.Chunk(2).Select(x => (x[0], x[1])).ToArray();
    static (string, string)[] Fonts(bool blank) => (blank ? new[] { ("", "Default") } : []).Concat(FontManager.Current.SystemFonts.Select(f => f.Name).Where(n => !n.StartsWith('@')).Distinct().Order().Select(n => (n, n))).ToArray();

    void Advanced() { _adv = !_adv; _cur = _adv ? "Look" : "Basics"; _find.Text = ""; Build(); _scroll.Offset = default; }

    // Sections

    /// <summary>The few settings most people want. Every one of them is also in its own section under Advanced.</summary>
    void Basics()
    {
        Language(); var names = Themes.All.Select(t => (t.Name, t.Name)).ToArray();
        Choice("Theme", null, names, () => S.Theme, v => { S.Theme = v; S.MatchWindows = false; S.CustomAccent = S.CustomBg = S.CustomSurface = S.CustomText = null; }, true); Sizes(); LightMode();
        Toggle("Resume where I left off", null, () => S.Resume, v => S.Resume = v); Toggle("Play the next file automatically", null, () => S.AutoNext, v => S.AutoNext = v);
        Toggle("Show subtitles", null, () => S.SubsOn, v => S.SubsOn = v); Range("Subtitle size", null, 12, 120, 1, () => S.SubSize, v => S.SubSize = v);
        UpdateToggles();
        Buttons("Everything else", "Colours, picture, sound, shortcuts, phone remote, downloads, browser and more.", Ui.Btn("Advanced", Advanced));
    }

    // Both names are always shown, so it can be found by someone who can't read the other language.
    void Language() => Choice("Language  ·  اللغة", null, O("en", "\u200EEnglish", "ar", "العربية"), () => S.Language, v => S.Language = v, false, () => Dispatcher.UIThread.Post(() => { _w.SetLanguage(); Build(); }));

    void Sizes() => Choice("Interface size", null, [(.85, "Small"), (1.0, "Normal"), (1.15, "Large"), (1.3, "Larger"), (1.5, "Largest")], () => S.UiScale, v => S.UiScale = v, true);
    void LightMode() => Toggle("Light mode", "Easiest on the PC. Off adds animations, preview pictures and a sharper picture.", () => S.Light, v => { if (v) S.MakeLight(); else S.MakeNormal(); }, true, () => Build());

    void UpdateToggles()
    {
        // Someone who turns automatic updates off still wants to hear about them, so the bread comes on with it.
        Toggle("Automatic updates", "Downloads and installs new versions by itself. Off means it only tells you.", () => S.Updates == "auto", v => { S.Updates = v ? "auto" : "ask"; if (!v) S.UpdatePopup = true; }, false, () => Build());
        if (S.Updates != "off") Toggle("Update notifications", "A slice of bread pops up in the corner, with 5 seconds to cancel. Off means updates go in quietly the next time you open the app.", () => S.UpdatePopup, v => S.UpdatePopup = v);
    }

    void Look()
    {
        Language(); Head("Theme");
        var wrap = new WrapPanel { Margin = new(0, 4, 0, 8) };
        foreach (var t in Themes.All)
        {
            bool on = S.Theme == t.Name; Color C(string c) => Color.Parse(c);
            var art = new Border { Height = 58, CornerRadius = new(6), Background = new SolidColorBrush(C(t.Bg)), Padding = new(9), Child = new Grid { RowDefinitions = new("*,Auto"), Children = {
                new Border { Width = 46, Height = 20, CornerRadius = new(4), HorizontalAlignment = HorizontalAlignment.Left, Background = new SolidColorBrush(C(t.Surface)) },
                new Grid { ColumnDefinitions = new("3*,4*"), Children = { new Border { Height = 4, CornerRadius = new(2), Background = new SolidColorBrush(C(t.Accent)) }, new Border { Height = 4, CornerRadius = new(2), Opacity = .3, Background = new SolidColorBrush(C(t.Text)) }.At(1) } }.At(0, 1) } } };
            var b = new Button { Width = 132, Margin = new(0, 0, 10, 10), Padding = new(6, 6, 6, 8), HorizontalContentAlignment = HorizontalAlignment.Stretch, Content = Ui.Stack(6, art, new TextBlock { Text = t.Name, FontSize = 12.5 }) }.Cls("card"); if (on) { b.BorderThickness = new(2); b.Res(Button.BorderBrushProperty, "TAccent"); }
            b.Click += (_, _) => { S.Theme = t.Name; S.MatchWindows = false; S.CustomAccent = S.CustomBg = S.CustomSurface = S.CustomText = null; _w.Save(true); Build(); }; wrap.Children.Add(b);
        }
        _page.Children.Add(wrap);
        var names = Themes.All.Select(t => (t.Name, t.Name)).ToArray();
        Toggle("Match Windows light and dark", "Switches between the two themes below when Windows does.", () => S.MatchWindows, v => S.MatchWindows = v, false, () => { _w.MatchWindows(); Dispatcher.UIThread.Post(() => Build()); });
        if (S.MatchWindows) { Choice("When Windows is light", null, names, () => S.LightTheme, v => S.LightTheme = v, false, _w.MatchWindows); Choice("When Windows is dark", null, names, () => S.DarkTheme, v => S.DarkTheme = v, false, _w.MatchWindows); }
        Head("Your colours"); Note("Start from any theme above, then change what you like. Picking a theme resets these.");
        var cur = () => Themes.Resolve(S);
        Colour("Accent", null, () => cur().Accent, v => S.CustomAccent = v, true); Colour("Background", null, () => cur().Bg, v => S.CustomBg = v, true);
        Colour("Panels", null, () => cur().Surface, v => S.CustomSurface = v, true); Colour("Text", null, () => cur().Text, v => S.CustomText = v, true);
        Buttons("Share this look", "Copies the colours, corners and bar style as text a friend can paste.", Ui.Btn("Copy", async () => { if (TopLevel.GetTopLevel(this)?.Clipboard is { } c) { await c.SetTextAsync(Themes.Export(S)); _w.Toast("Theme copied"); } }),
            Ui.Btn("Paste", async () => { if (TopLevel.GetTopLevel(this)?.Clipboard is { } c && await c.TryGetTextAsync() is { } t && Themes.Import(S, t)) { _w.Save(true); Build(); _w.Toast("Theme applied"); } else _w.Toast("No theme copied"); }));
        Head("Shape");
        Choice("Control bar", null, O("docked", "Full width", "floating", "Floating"), () => S.BarLayout, v => S.BarLayout = v, true);
        Choice("Seek bar", null, O("line", "Line", "thick", "Thick", "wave", "Wave", "bread", "Bread"), () => S.SeekStyle, v => { S.SeekStyle = v; _w.EndBread(true); }, true);
        Choice("Volume slider", "The slice toasts as you turn it up, and burns at the top.", [(true, "Slice of bread"), (false, "Plain")], () => S.VolumeBread ?? S.SeekStyle == "bread", v => S.VolumeBread = v, true);
        Toggle("Toaster heat", "The seek and volume bars glow hotter as they fill. Off uses the plain accent colour.", () => S.Heat, v => S.Heat = v, true);
        Range("Corner roundness", null, 0, 24, 1, () => S.Radius, v => S.Radius = v, "0", true); Range("Panel opacity", null, .5, 1, .02, () => S.PanelOpacity, v => S.PanelOpacity = v, "0%", true);
        Sizes();
        Choice("Interface font", null, Fonts(true), () => S.Font, v => S.Font = v, true);
        Head("Motion");
        Toggle("Animations", "Turn off for the lightest interface.", () => S.Animations, v => S.Animations = v, true); Range("Animation speed", null, .5, 2, .1, () => S.AnimSpeed, v => S.AnimSpeed = v, "0.0x", true);
        Head("Controls");
        Range("Hide controls after", "Seconds without moving the mouse.", .5, 10, .5, () => S.HideDelay, v => S.HideDelay = v, "0.0 s");
        Toggle("Show time left", null, () => S.ShowRemaining, v => S.ShowRemaining = v); Toggle("Preview pictures on the seek bar", null, () => S.Thumbnails, v => S.Thumbnails = v);
        Toggle("Skip buttons", null, () => S.ShowSkip, v => S.ShowSkip = v, true); Toggle("Speed button", null, () => S.ShowSpeed, v => S.ShowSpeed = v, true); Toggle("Screenshot button", null, () => S.ShowShot, v => S.ShowShot = v, true);
        Toggle("Pop-up messages", null, () => S.ToastMessages, v => S.ToastMessages = v); Choice("Messages pop up from", null, O("bottom", "Bottom", "top", "Top"), () => S.ToastSide, v => S.ToastSide = v, true);
    }

    void Playback()
    {
        LightMode();
        Toggle("Resume where I left off", null, () => S.Resume, v => S.Resume = v); Toggle("Play the next file automatically", null, () => S.AutoNext, v => S.AutoNext = v);
        Choice("Loop", null, O("off", "Off", "all", "Whole playlist", "one", "Current file"), () => S.Loop, v => S.Loop = v); Toggle("Shuffle", null, () => S.Shuffle, v => S.Shuffle = v);
        Toggle("Load the rest of the folder", "Opening one file also adds its neighbours to the playlist.", () => S.LoadSiblings, v => S.LoadSiblings = v);
        Range("Speed", null, .25, 4, .05, () => S.Speed, v => S.Speed = v, "0.00x"); Toggle("Remember speed", null, () => S.RememberSpeed, v => S.RememberSpeed = v); Toggle("Keep voices natural at other speeds", null, () => S.PitchCorrection, v => S.PitchCorrection = v);
        Range("Skip", null, 1, 60, 1, () => S.SkipShort, v => S.SkipShort = v, "0 s"); Range("Long skip", null, 10, 300, 5, () => S.SkipLong, v => S.SkipLong = v, "0 s");
        Toggle("Exact seeking", "Lands on the precise moment. Slower on large files.", () => S.PreciseSeek, v => S.PreciseSeek = v);
        Toggle("Start in full screen", null, () => S.StartFullscreen, v => S.StartFullscreen = v); Toggle("Pause when minimized", null, () => S.PauseOnMinimize, v => S.PauseOnMinimize = v); Toggle("Keep the screen awake", null, () => S.KeepAwake, v => S.KeepAwake = v);
        Choice("When everything has played", null, O("nothing", "Stay open", "close", "Close ToastiMedia"), () => S.EndAction, v => S.EndAction = v);
    }

    void Video()
    {
        Choice("Quality", Settings.IsWeakPc ? "Automatic uses Fastest on this PC." : "Automatic uses Balanced on this PC.", O("auto", "Automatic", "potato", "Fastest", "balanced", "Balanced", "high", "Best"), () => S.Quality, v => S.Quality = v, true);
        Choice("Hardware decoding", "Uses the graphics card. Turn off only if the picture is broken.", O("auto", "Automatic", "auto-copy", "Compatible", "no", "Off"), () => S.Hwdec, v => S.Hwdec = v);
        Choice("Renderer", "Takes effect after a restart.", O("angle", "Direct3D (recommended)", "wgl", "OpenGL"), () => S.Renderer, v => S.Renderer = v);
        Head("Picture");
        Choice("Fit", null, O("fit", "Whole picture", "crop", "Crop to fill", "stretch", "Stretch to fill"), () => S.Fit, v => S.Fit = v); Choice("Aspect ratio", null, O("auto", "From the file", "16:9", "16:9", "4:3", "4:3", "21:9", "21:9", "1:1", "1:1", "9:16", "9:16"), () => S.Aspect, v => S.Aspect = v);
        Choice("Rotation", null, [(0, "None"), (90, "90°"), (180, "180°"), (270, "270°")], () => S.Rotate, v => S.Rotate = v); Range("Zoom", null, -2, 3, .1, () => S.Zoom, v => S.Zoom = v, "0.0");
        Range("Brightness", null, -100, 100, 1, () => S.Brightness, v => S.Brightness = v); Range("Contrast", null, -100, 100, 1, () => S.Contrast, v => S.Contrast = v); Range("Saturation", null, -100, 100, 1, () => S.Saturation, v => S.Saturation = v); Range("Gamma", null, -100, 100, 1, () => S.Gamma, v => S.Gamma = v); Range("Hue", null, -100, 100, 1, () => S.Hue, v => S.Hue = v);
        Buttons("Reset picture", null, Ui.Btn("Reset", () => { S.Brightness = S.Contrast = S.Saturation = S.Gamma = S.Hue = S.Zoom = 0; S.Rotate = 0; S.Aspect = "auto"; S.Fit = "fit"; _w.Save(); Build(); }));
        Head("Processing");
        Choice("Deinterlace", "For old TV recordings with comb lines.", O("auto", "Automatic", "yes", "Always", "no", "Off"), () => S.Deinterlace, v => S.Deinterlace = v); Toggle("Smooth colour banding", null, () => S.Deband, v => S.Deband = v);
        Choice("HDR on normal screens", null, O("auto", "Automatic", "hable", "Filmic", "bt.2390", "Accurate", "mobius", "Natural", "clip", "Clip"), () => S.ToneMap, v => S.ToneMap = v);
        Head("Screenshots");
        Choice("Format", null, O("png", "PNG", "jpg", "JPEG", "webp", "WebP"), () => S.ShotFormat, v => S.ShotFormat = v); Toggle("Include subtitles", null, () => S.ShotSubs, v => S.ShotSubs = v);
        Buttons("Folder", S.ShotFolder is { Length: > 0 } f ? f : "Pictures\\ToastiMedia", Ui.Btn("Change", async () => { var r = await TopLevel.GetTopLevel(this)!.StorageProvider.OpenFolderPickerAsync(new()); if (r.Count > 0 && r[0].TryGetLocalPath() is { } p) { S.ShotFolder = p; _w.Save(); Build(); } }));
    }

    void Audio()
    {
        Choice("Output device", null, _w.P.AudioDevices().ToArray(), () => S.AudioDevice, v => S.AudioDevice = v); Choice("Speakers", null, O("auto-safe", "Automatic", "stereo", "Stereo", "mono", "Mono", "5.1", "5.1", "7.1", "7.1"), () => S.Channels, v => S.Channels = v);
        Range("Loudest volume", "Above 100% boosts quiet files and may distort.", 100, 300, 10, () => S.VolumeMax, v => { S.VolumeMax = v; S.Volume = Math.Min(S.Volume, v); }, "0", true); Toggle("Even out loudness", "Lifts quiet speech and softens loud scenes.", () => S.Normalize, v => S.Normalize = v);
        Range("Audio delay", "Resets when the app closes.", -5, 5, .05, () => S.AudioDelay, v => S.AudioDelay = v, "0.00 s"); Input("Preferred languages", "Language codes in order, such as en,ja.", () => S.AudioLang, v => S.AudioLang = v, "en,ja");
        Head("Equalizer"); Toggle("Use equalizer", null, () => S.EqOn, v => S.EqOn = v);
        var presets = new (string, double[])[] { ("Flat", new double[10]), ("Bass", [6, 5, 4, 2, 0, 0, 0, 0, 0, 0]), ("Voices", [-4, -3, -1, 1, 3, 4, 4, 2, 0, -1]), ("Bright", [0, 0, 0, 0, 0, 1, 2, 4, 5, 6]), ("Night", [-6, -4, -2, 0, 2, 3, 2, 0, -2, -4]) };
        Buttons("Preset", null, presets.Select(p => Ui.Btn(p.Item1, () => { S.Eq = p.Item2.ToArray(); S.EqOn = true; _w.Save(); Build(); })).ToArray());
        var g = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Tag = "Equalizer bands " + L.T("Equalizer bands"), HorizontalAlignment = HorizontalAlignment.Left }.Ltr();
        for (int i = 0; i < 10; i++)
        {
            int k = i; var hz = Player.EqBands[i]; string n = hz >= 1000 ? hz / 1000 + "k" : hz.ToString(); var s = new Slider { Orientation = Orientation.Vertical, Minimum = -12, Maximum = 12, Height = 150, Value = S.Eq[i], HorizontalAlignment = HorizontalAlignment.Center }; Avalonia.Automation.AutomationProperties.SetName(s, n + " hertz");
            s.ValueChanged += (_, e) => { S.Eq[k] = Math.Round(e.NewValue, 1); _w.Save(); }; var t = Ui.Text(n, "hint"); t.HorizontalAlignment = HorizontalAlignment.Center; var st = Ui.Stack(2, s, t); st.Width = 38; g.Children.Add(st);
        }
        _page.Children.Add(g);
    }

    void Subs()
    {
        Toggle("Show subtitles", null, () => S.SubsOn, v => S.SubsOn = v); Toggle("Find subtitle files next to the video", null, () => S.SubAutoLoad, v => S.SubAutoLoad = v); Input("Preferred languages", "Language codes in order, such as en,ar.", () => S.SubLang, v => S.SubLang = v, "en");
        Head("Style"); Note("Changes show on the video right away.");
        Choice("Font", null, Fonts(false), () => S.SubFont, v => S.SubFont = v); Range("Size", null, 12, 120, 1, () => S.SubSize, v => S.SubSize = v); Toggle("Bold", null, () => S.SubBold, v => S.SubBold = v);
        Colour("Text colour", null, () => S.SubColor, v => S.SubColor = v ?? "#FFFFFF", false, false); Colour("Outline colour", null, () => S.SubOutline, v => S.SubOutline = v ?? "#000000", false, false);
        Range("Outline", null, 0, 8, .25, () => S.SubOutlineSize, v => S.SubOutlineSize = v, "0.0"); Range("Shadow", null, 0, 8, .5, () => S.SubShadow, v => S.SubShadow = v, "0.0"); Range("Background box", null, 0, 1, .05, () => S.SubBox, v => S.SubBox = v, "0%");
        Range("Height on screen", "100 is the bottom edge.", 0, 100, 1, () => S.SubPos, v => S.SubPos = v); Toggle("Move up when controls show", null, () => S.SubLift, v => S.SubLift = v);
        Toggle("Use my style everywhere", "Also restyles subtitles that bring their own design, such as anime signs.", () => S.SubOverride, v => S.SubOverride = v); Range("Delay", "Resets when the app closes.", -30, 30, .1, () => S.SubDelay, v => S.SubDelay = v, "0.0 s");
    }

    void Mouse()
    {
        var a = _w.Acts.Select(x => (x.Id, x.Label)).Prepend(("off", "Nothing")).ToArray(); var wheel = O("volume", "Volume", "seek", "Skip", "speed", "Speed", "zoom", "Zoom", "switch", "Next or previous", "off", "Nothing");
        Choice("Click", null, O("pause", "Play or pause", "off", "Nothing"), () => S.Click, v => S.Click = v); Choice("Double click", null, a, () => S.DoubleClick, v => S.DoubleClick = v); Choice("Middle click", null, a, () => S.MiddleClick, v => S.MiddleClick = v); Choice("Right click", null, a, () => S.RightClick, v => S.RightClick = v);
        Choice("Back side button", "The buttons under your thumb, if your mouse has them.", a, () => S.SideBack, v => S.SideBack = v); Choice("Forward side button", null, a, () => S.SideForward, v => S.SideForward = v);
        Choice("Wheel", null, wheel, () => S.Wheel, v => S.Wheel = v); Choice("Wheel with Ctrl held", null, wheel, () => S.WheelCtrl, v => S.WheelCtrl = v); Choice("Wheel with Shift held", null, wheel, () => S.WheelShift, v => S.WheelShift = v);
        Toggle("Reverse wheel direction", null, () => S.WheelInvert, v => S.WheelInvert = v); Toggle("Drag the video to move the window", null, () => S.DragWindow, v => S.DragWindow = v);
    }

    void Shortcuts()
    {
        Note("Click a box, then press the new keys. Press Delete to leave it empty, or Escape to cancel.");
        Toggle("Hotkeys that work everywhere", "The right-hand boxes work while you're in a game or another app.", () => S.HotkeysOn, v => S.HotkeysOn = v, false, () => { _w.Rekey(); Build(); });
        if (S.HotkeysOn) Buttons("Ready-made hotkeys", "Ctrl+Alt with Space, the arrows, M for mute and T to show or hide.", Ui.Btn("Use these", () => { foreach (var (i, k) in Suggested) S.Hotkeys[i] = k; Redo(); }), Ui.Btn("Clear all", () => { S.Hotkeys.Clear(); Redo(); }));
        Control Col(string t) { var x = Ui.Text(t, "hint"); x.Width = 150; ((TextBlock)x).TextAlignment = TextAlignment.Center; return x; }
        if (S.HotkeysOn) Row("", null, Ui.Line(6, Col("In ToastiMedia"), Col("Everywhere")));
        foreach (var a in _w.Acts)
        {
            Button Box(bool every)
            {
                Button b = null!; b = Ui.Btn(KeyText(a, every), () => { if (_captureBtn != null && _capture != null) _captureBtn.Content = KeyText(_capture, _captureEvery); (_capture, _captureEvery, _captureBtn) = (a, every, b); b.Content = "Press keys"; }); b.Width = 150; b.HorizontalContentAlignment = HorizontalAlignment.Center;
                Avalonia.Automation.AutomationProperties.SetName(b, a.Label + (every ? ", everywhere" : "")); return b;
            }
            bool taken = S.HotkeysOn && _w.Hot?.Taken.Contains(a.Id) == true;
            Row(a.Label, taken ? "Another app already uses this hotkey, so pick a different one." : null, S.HotkeysOn ? Ui.Line(6, Box(false), Box(true)) : Box(false));
        }
        Buttons("All shortcuts", null, Ui.Btn("Restore defaults", () => { S.Keys.Clear(); Redo(); }));
    }
    static readonly (string, string)[] Suggested = [("play", "Ctrl+Alt+Space"), ("next", "Ctrl+Alt+Right"), ("previous", "Ctrl+Alt+Left"), ("volup", "Ctrl+Alt+Up"), ("voldown", "Ctrl+Alt+Down"), ("mute", "Ctrl+Alt+M"), ("show", "Ctrl+Alt+T")];
    bool _captureEvery;
    /// <summary>Applies changed shortcuts and redraws the page where it was.</summary>
    void Redo() { _capture = null; _w.Rekey(); _w.Save(); double y = _scroll.Offset.Y; Build(); Dispatcher.UIThread.Post(() => _scroll.Offset = new(0, y), DispatcherPriority.Background); }
    string KeyText(Act a, bool every) => (every ? S.Hotkeys.GetValueOrDefault(a.Id) : _w.KeyOf(a)) is { Length: > 0 } k ? Ui.Pretty(k) : "None";

    /// <summary>Takes the next key press while a shortcut is being changed.</summary>
    public bool CaptureKey(KeyEventArgs e)
    {
        if (_capture == null || !IsEffectivelyVisible) return false;
        if (e.Key is Key.LeftCtrl or Key.RightCtrl or Key.LeftShift or Key.RightShift or Key.LeftAlt or Key.RightAlt or Key.LWin or Key.RWin) return true;
        if (e.Key == Key.Escape && e.KeyModifiers == KeyModifiers.None) { Redo(); return true; }
        return CaptureText(e.Key == Key.Delete && e.KeyModifiers == KeyModifiers.None ? "" : (_captureEvery && e.KeyModifiers.HasFlag(KeyModifiers.Meta) ? "Win+" : "") + Ui.KeyName(e));
    }

#if TESTHOOK
    public bool CaptureTest(string id, bool every, string k) { (_capture, _captureEvery) = (_w.Acts.First(a => a.Id == id), every); return CaptureText(k); }
#endif

    public bool CaptureText(string k)
    {
        if (_capture is not { } a || !IsEffectivelyVisible) return false; var map = _captureEvery ? S.Hotkeys : S.Keys;
        if (_captureEvery && k != "" && Hotkeys.Parse(k) == null) { _w.Toast("Hold Ctrl, Alt or Win as well, so typing still works in other apps"); return true; }
        if (k != "") foreach (var o in _w.Acts.Where(o => o != a && (_captureEvery ? S.Hotkeys.GetValueOrDefault(o.Id) : _w.KeyOf(o)) == k)) { map[o.Id] = ""; _w.Toast($"{Ui.Pretty(k)} moved from “{o.Label}”"); }
        map[a.Id] = k; Redo(); return true;
    }

    void Phone()
    {
        Toggle("Phone remote", "Control playback from any phone browser on the same Wi-Fi. Nothing to install.", () => S.Remote, v => S.Remote = v, false, () => { _w.StartRemote(); Build(); });
        if (!S.Remote) return;
        if (_w.Remote?.Error is { } err) Note(err);
        else if (_w.Remote is { Running: true } r)
        {
            var url = _w.RemoteUrl; var qr = new QrView(url + "#k=" + S.RemoteToken) { Width = 190, Height = 190 }.Ltr();
            var pin = Ui.Text(r.Pin[..3] + " " + r.Pin[3..], "h1", "num").Ltr(); var link = new SelectableTextBlock { Text = url, FontSize = 16 }.Ltr(); if (L.Arabic) link.HorizontalAlignment = pin.HorizontalAlignment = HorizontalAlignment.Left;
            var txt = Ui.Stack(6, Ui.Text("Scan with your phone's camera", "h2"), Ui.Text("Or type this address into the phone's browser:", "hint"), link, Ui.Text("and enter this code:", "hint"), pin, Ui.Text(r.Clients == 0 ? "No phone connected" : r.Clients == 1 ? "1 phone connected" : r.Clients + " phones connected", "hint")); txt.VerticalAlignment = VerticalAlignment.Center;
            _page.Children.Add(new Border { Padding = new(18), Margin = new(0, 8), HorizontalAlignment = HorizontalAlignment.Left, Child = Ui.Line(22, new Border { Background = Brushes.White, CornerRadius = new(8), Padding = new(10), Child = qr }, txt) }.Res(Border.BackgroundProperty, "TRaise").Res(Border.CornerRadiusProperty, "TRadius"));
            Note("If Windows asks about network access, allow private networks. Use this only on Wi-Fi you trust, because the connection is not encrypted.");
        }
        Input("Name shown on the phone", null, () => S.RemoteName, v => S.RemoteName = v == "" ? "ToastiMedia" : v);
        Input("Port", null, () => S.RemotePort.ToString(), v => { if (int.TryParse(v, out var p) && p is >= 1024 and <= 65535) { S.RemotePort = p; _w.StartRemote(); Dispatcher.UIThread.Post(() => Build()); } });
        Buttons("Unlink all phones", "Linked phones will need to scan or enter a code again.", Ui.Btn("Unlink", () => { S.RemoteToken = RemoteServer.NewToken(); _w.Save(); _w.StartRemote(); Build(); _w.Toast("All phones unlinked"); }));
    }

    void Downloads()
    {
        Note("For torrents you add yourself. Press Ctrl+D to open your downloads.");
        Buttons("Folder", S.TorrentFolder is { Length: > 0 } f ? f : "Downloads\\ToastiMedia", Ui.Btn("Change", async () => { var r = await TopLevel.GetTopLevel(this)!.StorageProvider.OpenFolderPickerAsync(new()); if (r.Count > 0 && r[0].TryGetLocalPath() is { } p) { S.TorrentFolder = p; _w.Save(); Build(); _w.Toast("New downloads will go there"); } }));
        void Apply() => _ = _w.Tor.ApplySettings();
        Toggle("Keep sharing after finishing", "Off means uploading stops once your files are complete.", () => S.TorrentShare, v => S.TorrentShare = v);
        Range("Upload limit", "In KB per second. Very low limits can slow your own download.", 10, 2000, 10, () => S.TorrentUp, v => { S.TorrentUp = v; Apply(); }); Range("Download limit", "In KB per second. 0 means no limit.", 0, 20000, 100, () => S.TorrentDown, v => { S.TorrentDown = v; Apply(); });
        Toggle("Open a port on the router", "Can find more people to download from. Windows may ask about network access.", () => S.TorrentPorts, v => S.TorrentPorts = v, false, Apply);
    }

    void Shell()
    {
        Choice("Minimize button", null, [(false, "Goes to the taskbar"), (true, "Hides in the tray")], () => S.MinToTray, v => S.MinToTray = v);
        Choice("Close button", "In the tray, music, downloads and the phone remote keep going.", [(false, "Quits ToastiMedia"), (true, "Hides in the tray")], () => S.CloseToTray, v => S.CloseToTray = v);
        Toggle("Always show the tray icon", "It's by the clock, sometimes behind the small arrow. Right-click it for controls.", () => S.TrayIcon, v => S.TrayIcon = v);
        Toggle("Start with Windows", "Waits in the tray when you sign in.", () => Autostart.On, v => { try { Autostart.On = v; } catch { _w.Toast("Windows didn't allow that"); } });
        Toggle("Remember window size and place", null, () => S.RememberPlace, v => S.RememberPlace = v);
        Toggle("Remember the queue", "Your playlist is there again when ToastiMedia starts.", () => S.KeepQueue, v => S.KeepQueue = v);
        Toggle("Remember what I played last", "Press play after starting to continue it.", () => S.KeepLast, v => S.KeepLast = v);
        Toggle("Show in Windows' media controls", "The taskbar, volume pop-up, lock screen, and keyboard and headset buttons can show and control what's playing.", () => S.MediaKeys, v => S.MediaKeys = v, false, () => { _w.StartMedia(); Build(); });
        if (S.MediaKeys) Toggle("Show a picture there", "The album cover, or a frame from the video.", () => S.MediaPicture, v => S.MediaPicture = v, false, _w.StartMedia);
        Buttons("Mini player", "A small window that stays on top. Ctrl+M switches it on and off.", Ui.Btn("Open", () => { _w.CloseSheet(); _w.Do("mini"); }));
    }

    void Browser()
    {
        Note("Uses the Edge engine already in Windows. It takes no memory until you open it. Press Ctrl+W to open or close it.");
        Toggle("Remember the last page", "Opens where you left off. Off starts at YouTube.", () => S.WebLast, v => S.WebLast = v);
        Toggle("Keep browser videos in history", "Only pages where a video played, stored on this PC.", () => S.WebHistory, v => S.WebHistory = v); if (!S.RememberHistory) Note("History is switched off in App and data, so nothing is kept.");
        Head("Extensions"); Note("Each one is downloaded from its maker's GitHub page when you first switch it on. Extensions can see the pages you visit.");
        foreach (var d in Extensions.All)
        {
            var t = new ToggleSwitch { IsChecked = S.WebExtensions.Contains(d.Id), OnContent = "", OffContent = "" };
            t.IsCheckedChanged += async (_, _) =>
            {
                bool on = t.IsChecked == true; if (on == S.WebExtensions.Contains(d.Id)) return; t.IsEnabled = false;
                try
                {
                    if (on && !Extensions.Have(d.Id)) { _w.Toast("Downloading " + d.Name); await Extensions.Get(d); }
                    if (on) S.WebExtensions.Add(d.Id); else S.WebExtensions.Remove(d.Id); _w.Save(); await Exts();
                }
                catch (Exception e) { S.WebExtensions.Remove(d.Id); t.IsChecked = false; _w.Toast($"Couldn't add {d.Name}: {e.Message}"); }
                t.IsEnabled = true;
            }; Row(d.Name, d.About, t);
        }
        foreach (var f in S.WebOwnExtensions.ToList()) Buttons(Path.GetFileName(f), f, Ui.Btn("Remove", async () => { S.WebOwnExtensions.Remove(f); _w.Save(); await Exts(); Build(); }));
        Buttons("Add your own", "Choose an unpacked Chrome extension, the folder with manifest.json in it. Only add ones you trust.", Ui.Btn("Choose folder", async () =>
        {
            var r = await TopLevel.GetTopLevel(this)!.StorageProvider.OpenFolderPickerAsync(new()); if (r.Count == 0 || r[0].TryGetLocalPath() is not { } p) return;
            if (!File.Exists(Path.Combine(p, "manifest.json"))) { _w.Toast("That folder has no manifest.json"); return; }
            if (!S.WebOwnExtensions.Contains(p)) S.WebOwnExtensions.Add(p); _w.Save(); await Exts(); Build();
        }));
        Head("Privacy"); bool sure = false; Button cb = null!; cb = Ui.Btn("Clear browser data", () =>
        {
            if (!sure) { sure = true; cb.Content = "Click again to clear"; return; } _w.ClearWeb(); cb.Content = "Cleared"; cb.IsEnabled = false;
        }); Buttons("Sign-ins, cookies and saved pages", "Signs you out everywhere in this browser.", cb);
    }
    async Task Exts() { if (await _w.SyncWeb() is { } e) _w.Toast("The browser refused an extension: " + e); }

    Border? _updNotes; TextBlock? _updText; Button? _updGo;
    void Updates()
    {
        Toggle("Look for new versions", "Off means ToastiMedia never checks unless you press the button below.", () => S.Updates != "off", v => S.Updates = v ? "auto" : "off", false, () => Build());
        if (S.Updates != "off") UpdateToggles();
        Note("ToastiMedia asks GitHub when it starts and twice a day. It sends nothing about you, though GitHub sees your internet address. Updates never go in while something is playing or downloading.");
        _updText = Ui.Text("", "hint"); _updGo = Ui.Btn("", () => { if (Updater.Now is Updater.State.Ready or Updater.State.Available) _w.UpdateNow(); else _ = Updater.Check(S.Updates == "auto", true); }, true);
        _page.Children.Add(new Grid { ColumnDefinitions = new("*,Auto"), MinHeight = 46, Tag = "Check for updates version", Children = { Ui.Stack(1, new TextBlock { Text = "ToastiMedia " + Updater.Current.ToString(3) }, _updText), _updGo.At(1) } });
        _updNotes = new Border { IsVisible = false, Padding = new(14, 6, 14, 12), CornerRadius = new(8) }.Res(Border.BackgroundProperty, "TBg"); _page.Children.Add(_updNotes);
        Toggle("Show what's new after an update", "Opens once, never over a video.", () => S.ShowNews, v => S.ShowNews = v);
        var past = Ui.Stack(4); Button find = null!; find = Ui.Btn("Show versions", async () =>
        {
            find.IsEnabled = false; past.Children.Clear();
            try
            {
                var l = await Updater.Older(); if (l.Count == 0) past.Children.Add(Ui.Text("There's no older version that can be installed from here.", "hint"));
                foreach (var v in l)
                {
                    bool sure = false; Button go = null!; go = Ui.Btn("Go back", async () =>
                    {
                        if (!sure) { sure = true; go.Content = "Click again to go back"; return; }
                        go.IsEnabled = false; if (await Updater.GoBack(v.Version)) { S.Updates = "ask"; _w.Save(); _w.UpdateNow(); } else { sure = false; go.Content = "Go back"; go.IsEnabled = true; _w.Toast(Updater.Detail == "" ? "An update is already running" : Updater.Detail); }
                    });
                    past.Children.Add(new Grid { ColumnDefinitions = new("*,Auto"), Children = { Ui.Stack(1, new TextBlock { Text = "Version " + v.Version }, Ui.Text(v.Date.ToLocalTime().ToString("d MMMM yyyy"), "hint")), go.At(1) } });
                }
            }
            catch { past.Children.Add(Ui.Text("Couldn't reach GitHub.", "hint")); }
            find.IsEnabled = true;
        });
        Buttons("Go back to an older version", "Only versions published on ToastiMedia's GitHub page. New versions then wait for your OK.", find); _page.Children.Add(past);
        Buttons("Patch notes", "What changed in every version.", Ui.Btn("What's new", () => _w.Do("news")), Ui.Btn("Open release page", () => MainWindow.OpenPage(Updater.Page))); UpdateChanged();
    }

    public void UpdateChanged()
    {
        if (_updText == null || _updGo == null) return; var v = Updater.Latest?.ToString(3);
        _updText.Text = Updater.Now switch { Updater.State.Checking => "Checking", Updater.State.UpToDate => "You have the newest version", Updater.State.Available => $"Version {v} is out. {Updater.Detail}".Trim(), Updater.State.Downloading => $"Downloading {v}  {Updater.Percent}%", Updater.State.Ready => $"Version {v} is ready", Updater.State.Failed => Updater.Detail, _ => "Not checked yet" };
        _updGo.Content = Updater.Now switch { Updater.State.Ready => "Restart now", Updater.State.Available => Updater.Detail == "" ? "Download" : "Open page", _ => "Check now" };
        if (_updNotes != null) { bool n = Updater.Notes != "" && Updater.Now is Updater.State.Ready or Updater.State.Available or Updater.State.Downloading; _updNotes.IsVisible = n; _updNotes.Child = n ? NewsPanel.Render(Updater.Notes) : null; }
        _updGo.IsEnabled = Updater.Now is not (Updater.State.Checking or Updater.State.Downloading);
    }

    void Experimental()
    {
        Head("Auto captions"); Note("Writes captions from the sound using a speech model on this PC. Nothing is uploaded. It takes extra power while it works, and it can mishear.");
        Toggle("Auto captions", "Starts by itself on videos without subtitles. You can also start it from the subtitle menu.", () => S.Captions, v => S.Captions = v, false, () => { if (S.Captions && !_w.P.Idle && !_w.P.Tracks().Any(t => t.Type == "sub")) _w.StartCaptions(); });
        Choice("Model", "Bigger models hear better and work slower.", O("tiny", "Tiny, fastest", "base", "Base", "small", "Small, most accurate"), () => S.CaptionModel, v => S.CaptionModel = v, false, () => Build());
        if (!File.Exists(Captions.ModelPath(S.CaptionModel)))
        {
            var mb = S.CaptionModel switch { "tiny" => 31, "small" => 181, _ => 57 }; Button b = null!;
            b = Ui.Btn($"Download {mb} MB", async () => { b.IsEnabled = false; try { await Fetch(S.CaptionModel, p => Dispatcher.UIThread.Post(() => b.Content = $"{p}%")); _w.Toast("Model ready"); Build(); } catch (Exception e) { b.IsEnabled = true; b.Content = "Try again"; _w.Toast("Download failed: " + e.Message); } }, true);
            Buttons("This model isn't on your PC yet", "From huggingface.co/ggerganov/whisper.cpp", b);
        }
        Choice("Spoken language", null, O("auto", "Detect", "en", "English", "ar", "Arabic", "es", "Spanish", "fr", "French", "de", "German", "it", "Italian", "pt", "Portuguese", "ru", "Russian", "tr", "Turkish", "hi", "Hindi", "ja", "Japanese", "ko", "Korean", "zh", "Chinese"), () => S.CaptionLang, v => S.CaptionLang = v);
        Toggle("Translate to English", null, () => S.CaptionTranslate, v => S.CaptionTranslate = v); Toggle("Use the graphics card", "Falls back to the processor if it can't.", () => S.CaptionGpu, v => S.CaptionGpu = v); Range("Processor threads", "Fewer leaves more room for smooth playback.", 1, Math.Max(2, Environment.ProcessorCount), 1, () => S.CaptionThreads, v => S.CaptionThreads = (int)v);
        Head("Effects");
        Choice("Music visualizer", "Shown for audio files without cover art.", O("off", "Off", "spectrum", "Spectrum", "wave", "Waveform"), () => S.Visualizer, v => S.Visualizer = v); Toggle("Motion smoothing", "Blends frames to match your screen. Uses more graphics power.", () => S.Interpolation, v => S.Interpolation = v);
    }

    static async Task Fetch(string model, Action<int> progress)
    {
        var name = $"ggml-{model}-q5_1.bin"; var dir = Path.Combine(Settings.Dir, "models"); Directory.CreateDirectory(dir); var to = Path.Combine(dir, name);
        using var http = new HttpClient(); using var r = await http.GetAsync("https://huggingface.co/ggerganov/whisper.cpp/resolve/main/" + name, HttpCompletionOption.ResponseHeadersRead); r.EnsureSuccessStatusCode();
        long total = r.Content.Headers.ContentLength ?? 0, done = 0; int last = -1;
        await using (var i = await r.Content.ReadAsStreamAsync()) await using (var o = File.Create(to + ".part"))
        {
            var buf = new byte[1 << 17]; int n;
            while ((n = await i.ReadAsync(buf)) > 0) { await o.WriteAsync(buf.AsMemory(0, n)); done += n; int p = total > 0 ? (int)(done * 100 / total) : 0; if (p != last) progress(last = p); }
        }
        if (total > 0 && done != total) throw new IOException("the connection dropped");
        // Whisper reads this with native code, so take only the exact files that were checked.
        var sum = model switch { "tiny" => "818710568da3ca15689e31a743197b520007872ff9576237bda97bd1b469c3d7", "small" => "ae85e4a935d7a567bd102fe55afc16bb595bdb618e11b2fc7591bc08120411bb", _ => "422f1ae452ade6f30a004d7e5c6a43195e4433bc370bf23fac9cc591f01a8898" };
        string got; await using (var f = File.OpenRead(to + ".part")) got = Convert.ToHexStringLower(await System.Security.Cryptography.SHA256.HashDataAsync(f));
        if (got != sum) { File.Delete(to + ".part"); throw new IOException("the download didn't match its checksum"); } File.Move(to + ".part", to, true);
    }

    void Data()
    {
        Toggle("Remember history", "Needed for resume and the recent list. Stored only on this PC.", () => S.RememberHistory, v => S.RememberHistory = v); Buttons("History", null, Ui.Btn("Clear history", () => { History.Clear(); _w.Toast("History cleared"); }));
        Toggle("Use one window", "New files open in the window that's already running.", () => S.SingleInstance, v => S.SingleInstance = v);
        Buttons("Open videos with ToastiMedia", "Adds it to Windows' list of apps. You then choose it as the default yourself.", Ui.Btn("Add to Windows", () => { FileTypes.Register(); _w.Toast("Added. Pick ToastiMedia in the Windows page that opened"); }), Ui.Btn("Remove", () => { FileTypes.Unregister(); _w.Toast("Removed from Windows"); }));
        Buttons("Settings file", "Safe to share. Your phone link, addons, extensions and folders are left out, and an import never changes them.", Ui.Btn("Export", async () =>
        {
            var f = await TopLevel.GetTopLevel(this)!.StorageProvider.SaveFilePickerAsync(new() { SuggestedFileName = "toastimedia-settings.json" }); if (f?.TryGetLocalPath() is not { } p) return;
            var c = Settings.Read(S.ToJson()); Keep(new Settings(), c); c.RemoteToken = ""; c.Addons.Clear(); Settings.WriteSafe(p, c.ToJson()); _w.Toast("Settings exported");
        }), Ui.Btn("Import", async () => { var f = await _w.Pick("Import settings", false, [".json"]); if (f.Count == 0) return; try { var n = Settings.Read(File.ReadAllText(f[0])); Keep(S, n); Copy(n); _w.Toast("Settings imported"); } catch { _w.Toast("That isn't a ToastiMedia settings file"); } }));
        bool sure = false; Button rb = null!; rb = Ui.Btn("Reset everything", () => { if (!sure) { sure = true; rb.Content = "Click again to reset"; return; } Copy(new Settings { RemoteToken = S.RemoteToken, Addons = S.Addons, WebExtensionIds = S.WebExtensionIds }); _w.Toast("Settings reset"); }); Buttons("Start over", "Your addons stay.", rb);
        Buttons("Data folder", "Settings, history and downloads list.", Ui.Btn("Open", () => MainWindow.OpenPage(Settings.Dir)));
        Head("About"); Note($"ToastiMedia {typeof(App).Assembly.GetName().Version?.ToString(3)}. Playback by mpv and FFmpeg, interface by Avalonia, captions by whisper.cpp."); Note("Created by therealbrott (37%: idea, features, design, coding, testing). Code by Claude (63%)."); Note("Copyright © 2026 therealbrott. Free software under GPL v3, with no warranty. You can share and change it if you keep the credit and the source code open. Please don't sell it.");
        Buttons("License", "The full rules, and the software ToastiMedia is built on.", Ui.Btn("Open", () => MainWindow.OpenPage("https://github.com/therealbrott/ToastiMedia/blob/main/NOTICE.md")));
    }

    /// <summary>Things a settings file from someone else must not decide, and that say something about this PC.</summary>
    internal static void Keep(Settings from, Settings to)
    {
        foreach (var k in new[] { "RemoteToken", "Addons", "Remote", "RemotePort", "RemoteName", "Updates", "UpdatePopup", "UpdateTold", "WebExtensions", "WebOwnExtensions", "WebExtensionIds", "TorrentFolder", "ShotFolder", "AudioDevice", "BreadAsked", "BeforeBread" })
        { var p = typeof(Settings).GetProperty(k)!; p.SetValue(to, p.GetValue(from)); }
    }

    void Copy(Settings n)
    {
        foreach (var p in typeof(Settings).GetProperties().Where(p => p.CanWrite && p.GetMethod!.IsStatic == false)) p.SetValue(S, p.GetValue(n));
        _w.Rekey(); _w.Save(true); _w.StartRemote(); Build();
    }
}

public sealed class QrView : Control
{
    readonly bool[,] _m; public QrView(string text) { _m = Qr.Encode(text); Avalonia.Automation.AutomationProperties.SetName(this, "Pairing QR code"); }
    public override void Render(DrawingContext c)
    {
        int n = _m.GetLength(0); double k = Math.Floor(Math.Min(Bounds.Width, Bounds.Height) / n), o = Math.Floor((Bounds.Width - k * n) / 2);
        using var _ = c.PushRenderOptions(new RenderOptions { EdgeMode = EdgeMode.Aliased });
        for (int y = 0; y < n; y++) for (int x = 0; x < n; x++) if (_m[y, x]) c.FillRectangle(Brushes.Black, new Rect(o + x * k, o + y * k, k, k));
    }
}
