using Avalonia;
using Avalonia.Controls;
using Avalonia.Platform;
using Avalonia.Styling;
using Avalonia.Threading;

namespace ToastiMedia;

/// <summary>How the app sits in Windows: tray, updates, media keys, mini player, window place, sleep timer.</summary>
public sealed partial class MainWindow
{
    TrayIcon? _tray; NativeMenuItem? _trayPlay; MediaKeys? _keys; bool _hidden, _quit, _mini, _opened; WindowState _shownAs;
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
        if (Program.StartHidden) { _shownAs = WindowState; ShowInTaskbar = false; WindowState = WindowState.Minimized; }
        PositionChanged += (_, _) => NotePlace();
        if (Application.Current!.PlatformSettings is { } ps) { ps.ColorValuesChanged += (_, _) => Dispatcher.UIThread.Post(MatchWindows); MatchWindows(); }
    }

    void NotePlace() { if (_opened && !_mini && !_hidden && WindowState == WindowState.Normal && Position.X > -30000) (S.WinX, S.WinY) = (Position.X, Position.Y); }

    /// <summary>Runs once. Showing the window again from the tray raises Opened again.</summary>
    void FirstOpen()
    {
        _opened = true; if (Program.StartHidden) HideToTray();
        try { if (S.MediaKeys && TryGetPlatformHandle() is { } h) _keys = new MediaKeys(h.Handle, b => Dispatcher.UIThread.Post(() => MediaButton(b))); } catch { }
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
        Updater.Changed += () => Dispatcher.UIThread.Post(UpdateChanged); if (Updater.FailedBefore) Toast("The last update couldn't be installed. See Settings, Updates");
        DispatcherTimer.RunOnce(AutoCheck, TimeSpan.FromSeconds(5)); DispatcherTimer.Run(() => { AutoCheck(); return true; }, TimeSpan.FromHours(12));
    }

    void SaveShell()
    {
        S.WinMax = WindowState == WindowState.Maximized || _hidden && _shownAs == WindowState.Maximized;
        SaveSession();
        _keys?.Dispose(); _keys = null; _tray?.Dispose(); _tray = null;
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

    void UpdateTray()
    {
        bool on = _hidden || S.TrayIcon || S.MinToTray || S.CloseToTray;
        if (on && _tray == null)
        {
            NativeMenuItem M(string t, Action a) { var i = new NativeMenuItem(t); i.Click += (_, _) => a(); return i; }
            var menu = new NativeMenu { M("Show ToastiMedia", ShowWindow), new NativeMenuItemSeparator(), (_trayPlay = M("Play", () => Do("play"))), M("Next", () => Do("next")), M("Previous", () => Do("previous")), M("Mute or unmute", () => Do("mute")),
                new NativeMenuItemSeparator(), M("Settings", () => { ShowWindow(); ShowSettings("Window and tray"); }), M("Check for updates", () => { ShowWindow(); ShowSettings("Updates"); _ = Updater.Check(S.Updates == "auto", true); }), M("Quit", Quit) };
            _tray = new TrayIcon { Icon = Icon, ToolTipText = "ToastiMedia", Menu = menu }; _tray.Clicked += (_, _) => { if (_hidden || WindowState == WindowState.Minimized) ShowWindow(); else HideToTray(); };
        }
        if (_tray != null) _tray.IsVisible = on;
    }

    /// <summary>Keeps Windows' media pop-up and the tray in step with what's playing.</summary>
    void PushShell()
    {
        if (_web != null) { try { _keys?.Show(null, true); } catch { } return; }
        var t = P.Idle ? null : List.Current?.Title ?? "ToastiMedia";
        try { _keys?.Show(t, P.Paused); } catch { _keys?.Dispose(); _keys = null; }
        if (_tray == null) return; var tip = t ?? "ToastiMedia"; if (tip.Length > 60) tip = tip[..60]; if (_tray.ToolTipText != tip) _tray.ToolTipText = tip;
        var h = P.Idle || P.Paused ? "Play" : "Pause"; if (_trayPlay!.Header != h) _trayPlay.Header = h;
    }

    void MediaButton(MediaKeys.Button b)
    {
        switch (b)
        {
            case MediaKeys.Button.Play: if (_web != null || P.Idle) Do("play"); else P.Pause(false); break;
            case MediaKeys.Button.Pause: P.Pause(true); break;
            case MediaKeys.Button.Stop: Do("stop"); break;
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
        if (_updBtn.IsVisible == (ready || there) && (string?)_updBtn.Content == (ready ? "Restart to update" : "Update available")) return;
        _updBtn.Content = ready ? "Restart to update" : "Update available"; _updBtn.IsVisible = ready || there;
        if (ready) Toast($"ToastiMedia {Updater.Latest} is ready. It installs next time you open the app"); else if (there) Toast($"ToastiMedia {Updater.Latest} is out");
    }

    public void UpdateNow()
    {
        if (Updater.Now == Updater.State.Ready) { if (Updater.Reopen(List.Current is { IsLocal: true } m && !P.Idle ? [m.Path] : [])) Quit(); else Toast("Close ToastiMedia and open it again to update"); }
        else if (Updater.Now == Updater.State.Available && Updater.Detail == "") _ = Updater.Check(true, true);
        else OpenPage(Updater.Page);
    }

    public static void OpenPage(string url) { try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url) { UseShellExecute = true }); } catch { } }
}
