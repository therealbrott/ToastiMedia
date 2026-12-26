using Avalonia;
using Avalonia.Controls;
using Avalonia.Platform;
using Avalonia.Styling;
using Avalonia.Threading;

namespace ToastiMedia;

/// <summary>How the app sits in Windows: tray, updates, media keys, mini player, window place, sleep timer.</summary>
public sealed partial class MainWindow
{
    TrayIcon? _tray; NativeMenuItem? _trayPlay; MediaKeys? _keys; Hotkeys? _hot; bool _hidden, _quit, _mini, _opened; WindowState _shownAs;
    (PixelPoint Pos, double W, double H, WindowState State) _full; DateTime? _sleepAt; bool _sleepAtEnd;

    // Starting

    void Place()
    {
        if (S.RememberPlace && S.WinX is { } x && S.WinY is { } y)
        {
            // Only go back to the old spot if a screen is still there, and keep the whole window on it.
            if (Screens.All.FirstOrDefault(s => s.WorkingArea.Contains(new PixelPoint(x + 60, y + 15))) is { } on)
            {
                var a = on.WorkingArea; int w = (int)(Width * on.Scaling), h = (int)(Height * on.Scaling);
                WindowStartupLocation = WindowStartupLocation.Manual; Position = new(Math.Max(a.X, Math.Min(x, a.Right - w)), Math.Max(a.Y, Math.Min(y, a.Bottom - h)));
            }
            if (S.WinMax) WindowState = WindowState.Maximized;
        }
        if (WindowStartupLocation != WindowStartupLocation.Manual) WindowStartupLocation = WindowStartupLocation.CenterScreen;
        if (Program.StartMin) WindowState = WindowState.Minimized; if (Program.StartQuiet) ShowActivated = false;
        if (Program.StartHidden) { _shownAs = WindowState; ShowInTaskbar = false; WindowState = WindowState.Minimized; }
        PositionChanged += (_, _) => NotePlace();
        if (Application.Current!.PlatformSettings is { } ps) { ps.ColorValuesChanged += (_, _) => Dispatcher.UIThread.Post(MatchWindows); MatchWindows(); }
    }

    void NotePlace() { if (_opened && !_mini && !_hidden && WindowState == WindowState.Normal && Position.X > -30000) (S.WinX, S.WinY) = (Position.X, Position.Y); }

    /// <summary>Runs once. Showing the window again from the tray raises Opened again.</summary>
    void FirstOpen()
    {
        _opened = true; if (Program.StartHidden) HideToTray();
        StartMedia(); try { if (TryGetPlatformHandle() is { } h) { _hot = new Hotkeys(this, h.Handle, Global); Rekey(); if (_hot.Taken.Count > 0) Toast("Another app is using one of your hotkeys. See Settings, Advanced, Shortcuts"); } } catch { }
        OfferBread();
        LoadSession();
        UpdateTray(); FrameColour();
        var now = Updater.Current.ToString(3); if (S.LastVersion != now)
        {
            // Never cover a video that is starting. The notes then wait for the next ordinary start.
            bool wait = S.LastVersion != "" && S.ShowNews && (Program.Args.Length > 0 || Program.StartHidden);
            bool older = Version.TryParse(S.LastVersion, out var had) && had > Updater.Current; if (older) { Toast($"Back on {now}"); wait = false; }
            else if (S.LastVersion != "") { if (wait || !S.ShowNews) Toast($"Updated to {now}"); else Do("news"); }
            if (!wait) { S.LastVersion = now; S.Save(); }
        }
        Updater.Changed += () => Dispatcher.UIThread.Post(UpdateChanged); if (Updater.FailedBefore) Toast("The last update couldn't be installed. See Settings, Advanced, Updates");
        DispatcherTimer.RunOnce(AutoCheck, TimeSpan.FromSeconds(5)); DispatcherTimer.Run(() => { AutoCheck(); return true; }, TimeSpan.FromHours(12));
    }

    void SaveShell()
    {
        S.WinMax = WindowState == WindowState.Maximized || _hidden && _shownAs == WindowState.Maximized;
        SaveSession();
        _keys?.Dispose(); _keys = null; _hot?.Dispose(); _hot = null; _tray?.Dispose(); _tray = null; TidyShots(); _pop?.Close(); _pop = null;
    }

    public void MatchWindows()
    {
        if (!S.MatchWindows) return;
        var want = Application.Current!.PlatformSettings!.GetColorValues().ThemeVariant == PlatformThemeVariant.Light ? S.LightTheme : S.DarkTheme;
        if (S.Theme == want) return; S.Theme = want; S.CustomAccent = S.CustomBg = S.CustomSurface = S.CustomText = null; Save(true);
    }

    /// <summary>Windows 11 outlines windows in the user's Windows colour, which can clash with the theme, so use the theme's own.</summary>
    void FrameColour()
    {
        if (TryGetPlatformHandle() is not { } h) return; var c = Avalonia.Media.Color.Parse(Themes.Current.Surface); int v = c.R | c.G << 8 | c.B << 16;
        try { _ = DwmSetWindowAttribute(h.Handle, 34, ref v, 4); } catch { }
    }
    [System.Runtime.InteropServices.DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(nint h, int what, ref int v, int size);

    // Tray

    void MinimizeOrTray() { if (S.MinToTray) HideToTray(); else WindowState = WindowState.Minimized; }

    public void HideToTray()
    {
        if (_hidden) return; if (S.PauseOnMinimize) { P.Pause(true); _web?.Pause(); }
        if (WindowState != WindowState.Minimized) _shownAs = WindowState;
        _hidden = true; UpdateTray(); Hide();
    }

    public void ShowWindow()
    {
        if (_hidden) { ShowInTaskbar = true; Show(); _hidden = false; UpdateTray(); }
        if (WindowState == WindowState.Minimized) WindowState = _shownAs == WindowState.Minimized ? WindowState.Normal : _shownAs;
        Activate();
    }

    public void Quit() { _quit = true; Close(); }

    /// <summary>Switches the interface to the chosen language straight away.</summary>
    public void SetLanguage()
    {
        L.Use(S.Language); L.Refresh(this); if (_pop != null) L.Refresh(_pop); ApplyLook();
        if (_tray != null) { _tray.Dispose(); _tray = null; UpdateTray(); }
    }

    void UpdateTray()
    {
        bool on = _hidden || S.TrayIcon || S.MinToTray || S.CloseToTray;
        if (on && _tray == null)
        {
            NativeMenuItem M(string t, Action a) { var i = new NativeMenuItem(L.T(t)); i.Click += (_, _) => a(); return i; }
            var menu = new NativeMenu { M("Show ToastiMedia", ShowWindow), new NativeMenuItemSeparator(), (_trayPlay = M("Play", () => Do("play"))), M("Next", () => Do("next")), M("Previous", () => Do("previous")), M("Mute or unmute", () => Do("mute")),
                new NativeMenuItemSeparator(), M("Settings", () => { ShowWindow(); ShowSettings(); }), M("Check for updates", () => { ShowWindow(); ShowSettings("Updates"); _ = Updater.Check(S.Updates == "auto", true); }), M("Quit", Quit) };
            _tray = new TrayIcon { Icon = Icon, ToolTipText = "ToastiMedia", Menu = menu }; _tray.Clicked += (_, _) => { if (_hidden || WindowState == WindowState.Minimized) ShowWindow(); else HideToTray(); };
            // Windows only shows it once it belongs to the app.
            TrayIcon.SetIcons(Application.Current!, [_tray]);
        }
        if (_tray != null) _tray.IsVisible = on;
    }

    /// <summary>Keeps Windows' media pop-up and the tray in step with what's playing.</summary>
    void PushShell()
    {
        // The mini browser tells Windows about its own videos.
        if (_web != null) { _picFor = null; try { _keys?.Show(null); } catch { } return; }
        var t = P.Idle ? null : List.Current?.Title ?? "ToastiMedia";
        try { if (_keys != null) { _keys.Show(t == null ? null : Now(t)); ShowPicture(t == null); } } catch { _keys?.Dispose(); _keys = null; }
        if (_tray == null) return; var tip = t ?? "ToastiMedia"; if (tip.Length > 60) tip = tip[..60]; if (_tray.ToolTipText != tip) _tray.ToolTipText = tip;
        var h = L.T(P.Idle || P.Paused ? "Play" : "Pause"); if (_trayPlay!.Header != h) _trayPlay.Header = h;
    }

    // Windows' media controls

    public void StartMedia()
    {
        _keys?.Dispose(); _keys = null; _picFor = null;
        try { if (S.MediaKeys && TryGetPlatformHandle() is { } h) _keys = new MediaKeys(h.Handle, (b, v) => Dispatcher.UIThread.Post(() => MediaButton(b, v))); } catch { }
    }

    NowPlaying Now(string title)
    {
        string artist = P.Tag("artist"), radio = P.Tag("icy-title"); if (artist == "") artist = P.Tag("album_artist");
        // A video's own title tag is often junk, so only music uses it.
        if (radio != "") title = radio; else if (P.Tag("title") is { Length: > 0 } tag && (artist != "" || !P.HasVideo)) title = tag;
        return new(title, artist == "" ? "ToastiMedia" : artist, P.Tag("album"), P.Paused, P.Time, P.Duration, P.Speed, List.Items.Count > 1, true, S.Shuffle, S.Loop);
    }

    MediaItem? _picFor; int _picVer, _picTries; long _picAsked; double _picAt; string? _picFile; static byte[]? _markPng;

    /// <summary>The cover, or a frame from the video. mpv writes it to a small file, which is read and removed on a later tick.</summary>
    void ShowPicture(bool idle)
    {
        var m = List.Current; if (idle || _loadingFile) { if (idle) _picFor = null; return; }
        if (m != _picFor)
        {
            _picFor = m; _picVer++; _picTries = 0; _picFile = null; _keys!.Picture(_markPng ??= Mark());
            _picAt = S.MediaPicture ? P.Time + 2 : double.MaxValue;
        }
        if (_picFile != null)
        {
            byte[] raw; if (Environment.TickCount64 - _picAsked > 8000) { _picFile = null; return; }
            try { if (!File.Exists(_picFile)) return; using var f = new FileStream(_picFile, FileMode.Open, FileAccess.Read, FileShare.None); if (f.Length == 0) return; raw = new byte[f.Length]; f.ReadExactly(raw); } catch (IOException) { return; }
            try { File.Delete(_picFile); } catch { } _picFile = null; int v = _picVer; bool last = _picTries >= 3;
            _ = Task.Run(() => { try { if (Shrink(raw, !last) is { } p) Dispatcher.UIThread.Post(() => { if (v != _picVer) return; _picAt = double.MaxValue; try { _keys?.Picture(p); } catch { } }); } catch { } });
            return;
        }
        // Films often open on black, so a dark frame is tried again a little later.
        if (P.HasVideo && _picTries < 3 && (P.Time >= _picAt || P.Time < _picAt - 60 && _picAt < 1e9)) { _picTries++; _picAt = P.Time + 12; _picAsked = Environment.TickCount64; TidyShots(); _picFile = Path.Combine(Settings.Dir, $"now-{_picVer}-{_picTries}.jpg"); P.Mpv.Cmd("screenshot-to-file", _picFile, "video"); }
    }

    static void TidyShots() { try { foreach (var f in Directory.GetFiles(Settings.Dir, "now-*.jpg")) File.Delete(f); } catch { } }

    static byte[]? Shrink(byte[] raw, bool skipDark)
    {
        using var b = Avalonia.Media.Imaging.Bitmap.DecodeToWidth(new MemoryStream(raw), 320); int w = b.PixelSize.Width, h = b.PixelSize.Height; var px = new byte[w * h * 4];
        unsafe { fixed (byte* p = px) b.CopyPixels(new PixelRect(0, 0, w, h), (nint)p, px.Length, w * 4); }
        long sum = 0; for (int i = 0; i < px.Length; i += 4) sum += Math.Max(px[i], Math.Max(px[i + 1], px[i + 2]));
        if (skipDark && sum / (w * h) < 18) return null;
        var o = new MemoryStream(); b.Save(o, new Avalonia.Media.Imaging.PngBitmapEncoderOptions()); return o.ToArray();
    }

    static byte[] Mark() { using var b = new Avalonia.Media.Imaging.Bitmap(typeof(App).Assembly.GetManifestResourceStream("toast.ico")!); var o = new MemoryStream(); b.Save(o, new Avalonia.Media.Imaging.PngBitmapEncoderOptions()); return o.ToArray(); }

    // Hotkeys

    public Hotkeys? Hot => _hot;
    static readonly HashSet<string> Quiet = ["play", "back", "forward", "backlong", "forwardlong", "volup", "voldown", "mute", "next", "previous", "stop", "subs", "nextsub", "nextaudio", "subearly", "sublate", "slower", "faster", "normal",
        "frame", "frameback", "chapnext", "chapprev", "abloop", "loop", "shuffle", "screenshot", "show", "tray", "quit", "zoomin", "zoomout", "zoomreset", "rotate", "fit", "ontop"];

    void Global(string id)
    {
        if (_settings?.CaptureText(S.Hotkeys.GetValueOrDefault(id, "")) == true) return;
        // Anything that needs to be seen brings the window forward first.
        if (!Quiet.Contains(id)) ShowWindow(); Do(id);
    }

    // The bread

    Border? _bread;
    void OfferBread()
    {
        if (S.BreadAsked) return;
        if (S.BeforeBread == null) { S.BeforeBread = S.SeekStyle == "bread" ? "line" : S.SeekStyle; S.SeekStyle = "bread"; Save(true); }
        var bar = new SeekBar { Style2 = "bread", Heat = S.Heat, Duration = 100, Position = 64, Height = 40, IsHitTestVisible = false };
        var t = Ui.Text("The volume is a slice that toasts as it gets louder. This is optional: turn it off now, or keep it and change it any time in Settings > Advanced > Look.", "muted"); t.TextWrapping = Avalonia.Media.TextWrapping.Wrap;
        var no = Ui.Btn("Turn it off", () => EndBread(false)); var yes = Ui.Btn("Keep the bread", () => EndBread(true), true); var row = Ui.Line(8, no, yes); row.HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Right;
        _bread = new Border { Child = Ui.Stack(12, Ui.Text("Your player is now bread", "h2"), bar, t, row), Padding = new(20), Width = 380, Margin = new(20, 60, 20, 136), HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Left, VerticalAlignment = Avalonia.Layout.VerticalAlignment.Bottom,
            BoxShadow = Avalonia.Media.BoxShadows.Parse("0 8 30 0 #70000000") }.Res(Border.BackgroundProperty, "TSurface").Res(Border.CornerRadiusProperty, "TRadius");
        _bread.PointerPressed += (_, e) => e.Handled = true; _root.Children.Insert(_root.Children.IndexOf(_side), _bread); Fx.Show(_bread, true, "translateY(30px)", 320);
    }

    public void EndBread(bool keep)
    {
        if (!S.BreadAsked) { S.BreadAsked = true; if (!keep) S.SeekStyle = S.BeforeBread ?? "line"; S.BeforeBread = null; Save(true); }
        if (_bread is not { } b) return; _bread = null; Fx.Show(b, false, "translateY(30px)", 180); DispatcherTimer.RunOnce(() => _root.Children.Remove(b), Fx.Ms(200)); Focus();
    }

    void MediaButton(MediaKeys.Button b, long v)
    {
        switch (b)
        {
            case MediaKeys.Button.Play: if (_web != null || P.Idle) Do("play"); else P.Pause(false); break;
            case MediaKeys.Button.Pause: P.Pause(true); break;
            case MediaKeys.Button.Stop: Do("stop"); break;
            case MediaKeys.Button.Forward: Do("forward"); break;
            case MediaKeys.Button.Rewind: Do("back"); break;
            case MediaKeys.Button.Seek: P.Seek(v / 1000.0, S.PreciseSeek); break;
            case MediaKeys.Button.Shuffle: S.Shuffle = v != 0; Save(); break;
            case MediaKeys.Button.Loop: S.Loop = v switch { 1 => "one", 2 => "all", _ => "off" }; Save(); break;
            case MediaKeys.Button.Next: Do("next"); break;
            case MediaKeys.Button.Previous: Do("previous"); break;
        }
    }

    // Mini player

    void ToggleMini()
    {
        if (_mini)
        {
            MinWidth = 400; MinHeight = 300; (Width, Height, Position) = (_full.W, _full.H, _full.Pos); _mini = false; Topmost = S.OnTop; if (_full.State == WindowState.Maximized) WindowState = WindowState.Maximized; Reflow(); return;
        }
        var state = WindowState == WindowState.FullScreen ? _before : WindowState; bool resting = WindowState == WindowState.Normal; if (!resting) WindowState = WindowState.Normal;
        _full = (resting || S.WinX == null ? Position : new(S.WinX.Value, S.WinY!.Value), S.WinW, S.WinH, state); _mini = true;
        CloseSheet(); if (Fx.IsShown(_side)) Do("playlist");
        MinWidth = 320; MinHeight = 180; Width = 400; Height = 225; Topmost = true;
        if ((Screens.ScreenFromWindow(this) ?? Screens.Primary) is { } s) Position = new(s.WorkingArea.Right - (int)(416 * s.Scaling), s.WorkingArea.Bottom - (int)(241 * s.Scaling));
        Reflow();
    }

    // Sleep timer

    public string SleepText => _sleepAtEnd ? "end of file" : _sleepAt is { } t ? $"{Math.Max(1, Math.Ceiling((t - DateTime.UtcNow).TotalMinutes))} min" : "off";
    void SetSleep(int minutes, bool atEnd = false)
    {
        _sleepAtEnd = atEnd; _sleepAt = minutes > 0 ? DateTime.UtcNow.AddMinutes(minutes) : null;
        Toast(atEnd ? "Stopping after this file" : minutes > 0 ? $"Pausing in {minutes} minutes" : "Sleep timer off");
    }
    void CheckSleep() { if (_sleepAt is { } t && DateTime.UtcNow >= t) { _sleepAt = null; P.Pause(true); _web?.Pause(); Toast("Sleep timer paused playback"); } }

    // Updates

    void AutoCheck() { if (S.Updates != "off") _ = Updater.Check(S.Updates == "auto"); }

    void UpdateChanged()
    {
        _settings?.UpdateChanged(); bool ready = Updater.Now == Updater.State.Ready, there = Updater.Now == Updater.State.Available;
        if (ready && _wanted) { _wanted = false; UpdateNow(); return; }
        if (_wanted && _pop != null) { if (Updater.Now == Updater.State.Downloading) _pop.Set($"Baking ToastiMedia {Ver}", $"{Updater.Percent}% done", 0, false, null); else if (Updater.Now is Updater.State.Failed or Updater.State.Idle) { _wanted = false; _pop.Set("That didn't work", Updater.Detail == "" ? "Another update is already running." : Updater.Detail, 12, false, null, ("Close", ClosePop)); } }
        if (_updBtn.IsVisible == (ready || there) && (string?)_updBtn.Content == (ready ? "Restart to update" : "Update available")) return;
        _updBtn.Content = ready ? "Restart to update" : "Update available"; _updBtn.IsVisible = ready || there; if (S.UpdatePopup) return;
        if (ready) Toast($"ToastiMedia {Ver} is ready. It installs next time you open the app"); else if (there) Toast($"ToastiMedia {Ver} is out");
    }

    public void UpdateNow() => Restart(List.Current is { IsLocal: true } m && !P.Idle ? [Spot, m.Path] : [Spot]);
    /// <summary>Tells the next copy to open where this one was.</summary>
    string Spot => _hidden ? "--tray" : WindowState == WindowState.Minimized ? "--min" : IsActive ? "--front" : "--quiet";

    void Restart(string[] args)
    {
        if (Updater.Now == Updater.State.Ready) { if (Updater.Reopen(args)) Quit(); else Toast("Close ToastiMedia and open it again to update"); }
        else if (Updater.Now == Updater.State.Available && Updater.Detail == "") _ = Updater.Check(true, true);
        else OpenPage(Updater.Page);
    }

    // The bread that announces an update

    BreadPop? _pop; bool _wanted; string _skipped = ""; long _busyAt = -60000;
    static string Ver => Updater.Latest?.ToString(3) ?? "";
    void ClosePop() { _pop?.Shut(); _pop = null; }

    bool Playing => _loadingFile || !P.Idle && !P.Paused || _web is { HasVideo: true, Paused: false };

    /// <summary>True when a restart would lose nothing: no playback, downloads or captions running, and the queue is remembered.</summary>
    bool CanRestart() => !Playing && !_caps.Running && !Tor.Items.Any(m => m.State == MonoTorrent.Client.TorrentState.Downloading) && _web == null
        && (P.Idle && List.Items.Count == 0 || S.KeepQueue && S.KeepLast && !List.Items.Any(i => i.Private));

    void CheckPop()
    {
        long now = Environment.TickCount64; if (Playing) _busyAt = now;
        if (_pop is { Counting: true } && !CanRestart()) { ClosePop(); return; }
        if (_pop != null || _wanted || !S.UpdatePopup || S.Updates == "off" || Updater.Latest == null || _skipped == Ver || Program.Popped == Ver || _quit) return;
        bool auto = S.Updates == "auto";
        if (Updater.Now == Updater.State.Ready && auto)
        {
            if (now - _busyAt < 8000 || !CanRestart() || BreadPop.ScreenBusy()) return;
            Bake().Set($"ToastiMedia {Ver} is ready", "seconds until it restarts to update", 5, true, () => { _pop = null; if (CanRestart()) Restart([Spot, "--popped=" + Ver]); },
                ("Cancel", () => { _skipped = Ver; AfterNo("It'll go in next time you open ToastiMedia."); }));
        }
        else if (Updater.Now == Updater.State.Available && (!auto || Updater.Detail != "") && S.UpdateTold != Ver)
        {
            if (WindowState == WindowState.FullScreen || BreadPop.ScreenBusy()) return; bool page = Updater.Detail != "";
            Bake().Set($"ToastiMedia {Ver} is out", page ? "This one needs downloading from its page." : "Fresh from the toaster.", 25, false, () => { _pop = null; _skipped = Ver; },
                (page ? "Open page" : "Update now", () => { if (page) { _skipped = Ver; ClosePop(); } else { _wanted = true; _pop?.Set($"Baking ToastiMedia {Ver}", "Getting the ingredients", 0, false, null); } UpdateNow(); }),
                ("Not now", () => { _skipped = S.UpdateTold = Ver; Save(); AfterNo("You can still get it in Settings."); }));
        }
    }

    BreadPop Bake() { var p = _pop = new BreadPop(); p.Closed += (_, _) => { if (_pop == p) _pop = null; }; p.Pop(this); return p; }
    void AfterNo(string what) => _pop?.Set("No problem", what + " You can turn off automatic updates or this bread in Settings.", 12, false, () => _pop = null, ("Open settings", () => { ClosePop(); ShowWindow(); ShowSettings("Basics"); }), ("Close", ClosePop));

    public static void OpenPage(string url) { try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url) { UseShellExecute = true }); } catch { } }
}
