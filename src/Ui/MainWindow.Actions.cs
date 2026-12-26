using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Threading;

namespace ToastiMedia;

public sealed record Act(string Id, string Label, string Key, Action Run);

public sealed partial class MainWindow
{
    public readonly List<Act> Acts = new();
    readonly Dictionary<string, Act> _byKey = new();
    Point _press; bool _pressed, _dragged; long _lastMove; Point _lastPos; int _clickVer, _listVersion, _errors;
    bool _capsTrackAdded, _loadingFile; string? _capsFile; double _pendingStart; DateTime _lastNote; WindowState _before;

    void BuildActions()
    {
        void A(string id, string label, string key, Action run) => Acts.Add(new(id, label, key, run));
        A("play", "Play or pause", "Space", () => { if (P.Idle) { if ((List.Current ?? List.Items.FirstOrDefault()) is { } m) Play(m); else Do("open"); } else { P.Pause(!P.Paused); Pop(P.Paused ? "Playing" : "Paused"); } });
        A("back", "Skip back", "Left", () => Skip(-S.SkipShort)); A("forward", "Skip forward", "Right", () => Skip(S.SkipShort));
        A("backlong", "Skip back further", "Shift+Left", () => Skip(-S.SkipLong)); A("forwardlong", "Skip forward further", "Shift+Right", () => Skip(S.SkipLong));
        A("volup", "Volume up", "Up", () => SetVolume(S.Volume + 5)); A("voldown", "Volume down", "Down", () => SetVolume(S.Volume - 5));
        A("mute", "Mute", "M", () => { S.Mute = !S.Mute; Save(); Toast(S.Mute ? "Muted" : "Sound on"); });
        A("fullscreen", "Full screen", "F", ToggleFull);
        A("next", "Next in playlist", "N", () => { if (List.Next(S.Shuffle, S.Loop, false) is { } m) Play(m); else Toast("End of the playlist"); });
        A("previous", "Previous in playlist", "P", () => { if (!P.Idle && P.Time > 5) P.Seek(0); else if (List.Previous(S.Shuffle) is { } m) Play(m, false); });
        A("stop", "Stop", "S", () => { _playVer++; NotePos(); _loadingFile = false; P.Stop(); Tor.EndStream(); Refresh(); });
        A("subs", "Subtitles on or off", "V", () => { S.SubsOn = !S.SubsOn; Save(); Toast(S.SubsOn ? "Subtitles on" : "Subtitles off"); });
        A("nextsub", "Next subtitle track", "J", () => { S.SubsOn = true; Save(); P.Mpv.Cmd("cycle", "sub"); }); A("nextaudio", "Next audio track", "A", () => P.Mpv.Cmd("cycle", "audio"));
        A("addsub", "Add subtitle file", "Ctrl+T", async () => { var f = await Pick("Add subtitles", false, Media.Subs); if (f.Count > 0) AddSub(f[0]); });
        A("subearly", "Subtitles earlier", "G", () => { S.SubDelay = Math.Round(S.SubDelay - .1, 1); Save(); Toast($"Subtitle delay {S.SubDelay:0.0} s"); }); A("sublate", "Subtitles later", "H", () => { S.SubDelay = Math.Round(S.SubDelay + .1, 1); Save(); Toast($"Subtitle delay {S.SubDelay:0.0} s"); });
        A("slower", "Slower", "OemOpenBrackets", () => SetSpeed(S.Speed - .1)); A("faster", "Faster", "OemCloseBrackets", () => SetSpeed(S.Speed + .1)); A("normal", "Normal speed", "Back", () => SetSpeed(1));
        A("frame", "Next frame", "OemPeriod", () => P.Mpv.Cmd("frame-step")); A("frameback", "Previous frame", "OemComma", () => P.Mpv.Cmd("frame-back-step"));
        A("chapnext", "Next chapter", "PageDown", () => P.Mpv.Cmd("add", "chapter", "1")); A("chapprev", "Previous chapter", "PageUp", () => P.Mpv.Cmd("add", "chapter", "-1"));
        A("abloop", "Repeat a section (A-B)", "L", () => { string t = P.LoopA < 0 ? "Section start set" : P.LoopB < 0 ? "Repeating section" : "Section repeat off"; P.Mpv.Cmd("ab-loop"); Toast(t); });
        A("loop", "Change loop mode", "Ctrl+L", () => { S.Loop = S.Loop == "off" ? "all" : S.Loop == "all" ? "one" : "off"; Save(); Toast(S.Loop switch { "all" => "Looping the playlist", "one" => "Looping this file", _ => "Loop off" }); });
        A("shuffle", "Shuffle", "Ctrl+H", () => { S.Shuffle = !S.Shuffle; Save(); Toast(S.Shuffle ? "Shuffle on" : "Shuffle off"); });
        A("screenshot", "Take screenshot", "Ctrl+S", Shot);
        A("zoomin", "Zoom in", "Ctrl+OemPlus", () => { S.Zoom = Math.Min(3, S.Zoom + .1); Save(); }); A("zoomout", "Zoom out", "Ctrl+OemMinus", () => { S.Zoom = Math.Max(-2, S.Zoom - .1); Save(); }); A("zoomreset", "Reset zoom", "Ctrl+D0", () => { S.Zoom = 0; Save(); });
        A("rotate", "Rotate video", "R", () => { S.Rotate = (S.Rotate + 90) % 360; Save(); });
        A("fit", "Fit, crop or stretch", "Z", () => { S.Fit = S.Fit == "fit" ? "crop" : S.Fit == "crop" ? "stretch" : "fit"; Save(); Toast(S.Fit switch { "crop" => "Crop to fill", "stretch" => "Stretch to fill", _ => "Fit whole picture" }); });
        A("open", "Open files", "Ctrl+O", async () => Open(await Pick("Open files", true, Media.Video.Concat(Media.Audio).Concat(Media.Lists).Append(".torrent"))));
        A("openfolder", "Open folder", "Ctrl+Shift+O", async () => { var r = await StorageProvider.OpenFolderPickerAsync(new() { Title = L.T("Open folder"), AllowMultiple = true }); Open(r.Select(x => x.TryGetLocalPath()).OfType<string>()); });
        A("openurl", "Open link", "Ctrl+U", OpenLink); A("paste", "Play copied link or files", "Ctrl+V", Paste);
        A("savelist", "Save playlist", "Ctrl+Shift+S", SaveList);
        A("playlist", "Show playlist", "Ctrl+P", () => { Fx.Show(_side, !Fx.IsShown(_side), "translateX(60px)", 260); LayWeb(); });
        A("browser", "Mini browser", "Ctrl+W", () => { if (_web != null) CloseWeb(); else OpenWeb(); }); A("news", "What's new", "", () => Sheet(new NewsPanel(this))); A("history", "History", "Y", () => Sheet(_hist ??= new HistoryPanel(this)));
        A("downloads", "Downloads", "Ctrl+D", () => Sheet(_downs ??= new DownloadsPanel(this)));
        A("addons", "Browse addons", "Ctrl+B", () => Sheet(_addons ??= new AddonsPanel(this))); A("settings", "Settings", "F2", () => ShowSettings());
        A("remote", "Phone remote", "F3", () => ShowSettings("Phone remote"));
        A("ontop", "Keep on top", "T", () => { S.OnTop = !S.OnTop; Save(); Toast(S.OnTop ? "Staying on top" : "No longer on top"); });
        A("info", "File details", "I", Info);
        A("mini", "Mini player", "Ctrl+M", ToggleMini); A("tray", "Hide to tray", "Ctrl+Shift+M", HideToTray);
        A("show", "Show or hide ToastiMedia", "", () => { if (_hidden || WindowState == WindowState.Minimized || !IsActive) ShowWindow(); else MinimizeOrTray(); });
        A("quit", "Quit", "Ctrl+Q", Quit);
        Rekey();
    }

    public void Rekey() { _byKey.Clear(); foreach (var a in Acts) { var k = KeyOf(a); if (k != "") _byKey[k] = a; } _hot?.Set(S.HotkeysOn ? S.Hotkeys : []); }
    public string KeyOf(Act a) => S.Keys.TryGetValue(a.Id, out var k) ? k : a.Key;
    public void Do(string id) { if (!WebDo(id)) Run(id); }
    void Run(string id) => Acts.FirstOrDefault(a => a.Id == id)?.Run();
    void Pop(string t) { if (!Fx.IsShown(_bar)) Toast(t); }

    void Wire()
    {
        P.Loaded += () => Dispatcher.UIThread.Post(OnLoaded);
        P.Ended += (r, e) => Dispatcher.UIThread.Post(() => OnEnded(r, e));
        P.Changed += n => { if (n is "pause" or "chapter-list" or "idle-active" or "paused-for-cache" or "ab-loop-a" or "ab-loop-b" or "duration" or "track-list") Dispatcher.UIThread.Post(Refresh); };
        _seek.Seek += t => P.Seek(t, S.PreciseSeek); _seek.Hover += Hover;
        _thumbs.Ready += (_, b) => Dispatcher.UIThread.Post(() => { var o = _hoverImg.Source as IDisposable; _hoverImg.Source = b; o?.Dispose(); });
        _caps.Status += t => Toast(t); _caps.FileReady += f => Dispatcher.UIThread.Post(() => CaptionFile(f));
        _tick.Tick += (_, _) => Tick(); _tick.Start();
        _saver.Tick += (_, _) => { _saver.Stop(); S.Save(); };
        AddHandler(PointerMovedEvent, (_, e) => { var p = e.GetPosition(this); if (Math.Abs(p.X - _lastPos.X) + Math.Abs(p.Y - _lastPos.Y) < 2) return; _lastPos = p; _lastMove = Environment.TickCount64; Controls(true); MaybeDrag(e); }, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        PointerExited += (_, _) => _lastMove = Math.Min(_lastMove, Environment.TickCount64 - (long)(S.HideDelay * 1000) + 500);
        foreach (var v in new Control[] { _stage, _idle }) { v.PointerPressed += Press; v.PointerReleased += Release; }
        AddHandler(PointerWheelChangedEvent, Wheel);
        AddHandler(KeyDownEvent, Keys, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        AddHandler(DragDrop.DropEvent, (_, e) => { var f = e.DataTransfer.TryGetFiles()?.Select(x => x.TryGetLocalPath()).OfType<string>().ToList(); if (f is { Count: > 0 }) Open(f); else if (e.DataTransfer.TryGetText() is { } t) Open([t]); });
        SizeChanged += (_, _) => { Reflow(); if (WindowState == WindowState.Normal && !_mini && Bounds.Width > 100) (S.WinW, S.WinH) = (Bounds.Width, Bounds.Height); };
        PropertyChanged += (_, e) =>
        {
            if (e.Property != WindowStateProperty) return;
            if (WindowState == WindowState.Minimized && S.PauseOnMinimize) P.Pause(true);
            if (WindowState == WindowState.Minimized && _opened && !_hidden) { if (e.OldValue is WindowState was) _shownAs = was; if (S.MinToTray) Dispatcher.UIThread.Post(HideToTray); }
            bool full = WindowState == WindowState.FullScreen; _fullBtn.Content = Icons.Of(full ? Icons.Unfull : Icons.Full);
        };
        Themes.Changed += () => _seek.InvalidateVisual();
        Opened += (_, _) =>
        {
            if (_opened) return;
            _mark.RenderTransform = Avalonia.Media.Transformation.TransformOperations.Parse("translateY(0px)");
            StartRemote(); _ = Program.Listen(f => Dispatcher.UIThread.Post(() => { ShowWindow(); if (f.Length > 0) Open(f); }));
            if (S.StartFullscreen && !Program.StartHidden) ToggleFull();
            FirstOpen();
#if TESTHOOK
            StartHook();
#endif
        };
        _video.Ready += () => Dispatcher.UIThread.Post(() => { if (Program.Args.Length > 0) { var a = Program.Args; Program.Args = []; Open(a); } });
        Closing += (_, e) =>
        {
            if (!_quit && S.CloseToTray && e.CloseReason == WindowCloseReason.WindowClosing) { e.Cancel = true; HideToTray(); return; }
            NotePos(); SaveShell(); _web?.Shut(); _web = null; S.Save(); _remote?.Dispose(); _caps.Dispose(); _thumbs.Dispose(); _tick.Stop();
        };
        Closed += (_, _) => { P.Dispose(); Tor.Close(); };
    }

    /// <summary>Applies every setting now and writes the file shortly after, so dragging a slider does not hammer the disk.</summary>
    public void Save(bool look = false)
    {
        P.Apply(S); P.Mpv.Set("speed", S.Speed);
        if (look) { Themes.Apply(S); ApplyLook(); }
        UpdateTray(); LiftSubs(); Refresh(); _saver.Stop(); _saver.Start();
    }

    // Opening

    public async void Open(IEnumerable<string> inputs)
    {
        var a = inputs.ToList(); if (a.Count == 0) return;
        // Only torrents the user hands over directly arrive here. Playlists and addons can't add any.
        var tor = a.Where(Torrents.IsTorrent).ToList();
        if (tor.Count > 0)
        {
            _downs ??= new DownloadsPanel(this); if (!(Fx.IsShown(_sheet) && _sheetBox.Child == _downs)) Sheet(_downs);
            foreach (var x in tor) await _downs.Add(x); a = a.Except(tor).ToList(); if (a.Count == 0) return;
        }
        var subs = a.Where(x => Media.IsSub(x) && File.Exists(x)).ToList();
        if (subs.Count == a.Count) { if (P.Idle) Toast("Open a video first, then add subtitles"); else foreach (var s in subs) AddSub(s); return; }
        var got = await Task.Run(() => Media.Expand(a));
        if (got.Count == 0) { Toast("Nothing playable there"); return; }
        MediaItem first = got[0];
        if (S.LoadSiblings && got.Count == 1 && !first.IsUrl && a.Count == 1)
        {
            var dir = Path.GetDirectoryName(first.Path)!;
            var all = await Task.Run(() => { try { return Directory.EnumerateFiles(dir).Where(Media.IsMedia).Order(Media.Natural).ToList(); } catch { return []; } });
            got = all.Select(x => x == first.Path ? first : Media.Item(x)).ToList(); if (!got.Contains(first)) got.Insert(0, first);
        }
        if (got.Count == 1 && List.Items.FirstOrDefault(i => i.Path == first.Path) is { } had) first = had;
        else foreach (var g in got) List.Items.Add(g);
        Play(first);
        if (subs.Count > 0) _afterLoad = () => { foreach (var s in subs) AddSub(s); };
        if (got.Count > 1 && !Fx.IsShown(_side) && Bounds.Width > 800) Do("playlist");
    }
    Action? _afterLoad;

    public void PlayTorrent(MonoTorrent.Client.TorrentManager t, MonoTorrent.ITorrentManagerFile f)
    {
        var key = Torrents.Key(t, f); var m = List.Items.FirstOrDefault(i => i.Path == key);
        if (m == null) List.Items.Add(m = new MediaItem { Path = key, Title = Path.GetFileNameWithoutExtension(f.Path) }); CloseSheet(); Play(m);
    }

    int _playVer;
    public async void Play(MediaItem m, bool remember = true)
    {
        int ver = ++_playVer;
        if (m.IsWeb)
        {
            NotePos(); _loadingFile = false; P.Stop(); Tor.EndStream(); _caps.Stop(); List.Select(m, remember); _items.SelectedItem = m; OpenWeb(m.Path[4..]); Refresh(); SaveSession(); return;
        }
        CloseWeb();
        if (m.IsTorrent)
        {
            NotePos(); P.Stop(); _loadingFile = true; List.Select(m, remember); _title.Text = m.Title; Refresh(); Toast("Getting the first pieces");
            try { m.Source = await Tor.Open(m.Path); }
            catch (Exception e) { if (ver == _playVer) { _loadingFile = false; Refresh(); if (e is not OperationCanceledException) Toast("Can't play this yet: " + e.Message); } return; }
            if (ver != _playVer) return; _loadingFile = false;
        }
        else Tor.EndStream();
        NotePos(); _caps.Stop(); _capsTrackAdded = false; _capsFile = null;
        if (m.IsLocal && !File.Exists(m.Path)) { Toast("File not found: " + m.Title); if (++_errors < 5 && List.Items.Count > 1) { List.Select(m, remember); if (List.Next(false, "off", true) is { } n) Play(n); } return; }
        List.Select(m, remember); _thumbs.Release();
        _pendingStart = S.Resume ? History.ResumeAt(m.Path) : 0; _loadingFile = true;
        P.Load(m, _pendingStart); P.Mpv.Set("speed", S.Speed);
        _title.Text = m.Title; Title = m.Title + " - ToastiMedia"; _items.SelectedItem = m; _items.ScrollIntoView(m); Refresh(); SaveSession();
    }

    void OnLoaded()
    {
        _loadingFile = false; _errors = 0;
        if (_pendingStart > 0) Toast("Picking up at " + Ui.Time(_pendingStart));
        _time.Text = Ui.Time(P.Time); _dur.Text = Ui.Time(P.Duration); Reflow();
        _seek.Chapters = P.Chapters(); Refresh(); LiftSubs(); _lastMove = Environment.TickCount64;
        var tr = P.Tracks();
        if (S.Visualizer != "off" && !tr.Any(t => t.Type == "video") && tr.Any(t => t.Type == "audio")) P.Visualize(S.Visualizer);
        _afterLoad?.Invoke(); _afterLoad = null;
        if (S.Captions && S.SubsOn && List.Current?.IsLocal == true && tr.Any(t => t.Type == "audio") && !tr.Any(t => t.Type == "sub")) StartCaptions();
    }

    void OnEnded(EndReason r, string? err)
    {
#if TESTHOOK
        Console.WriteLine($"ended {r} {err}");
#endif
        if (r == EndReason.Error)
        {
            Toast($"Can't play {List.Current?.Title}: {err}"); _loadingFile = false;
            if (++_errors < 5 && S.AutoNext && List.Next(false, "off", true) is { } n) Play(n); return;
        }
        if (r != EndReason.Eof) { if (!_loadingFile) Refresh(); return; }
        if (List.Current is { Private: false } c && S.RememberHistory) History.Note(c.Path, c.Title, 0, P.Duration);
        if (_sleepAtEnd) { _sleepAtEnd = false; Refresh(); return; }
        if ((S.AutoNext || S.Loop == "one") && List.Next(S.Shuffle, S.Loop, true) is { } m) { Play(m); return; }
        if (S.EndAction == "close") Quit(); else { if (WindowState == WindowState.FullScreen) ToggleFull(); Refresh(); }
    }

    void NotePos()
    {
        if (S.RememberHistory && List.Current is { Private: false } c && !P.Idle && P.Duration > 0 && !_loadingFile) { History.Note(c.Path, c.Title, P.Time, P.Duration); FillRecent(); }
    }

    void FillRecent()
    {
        _recent.Children.Clear(); if (!S.RememberHistory) return;
        var h = History.Items.Where(x => Media.IsUrl(x.Path) || x.Path.StartsWith("web:") || x.Path.StartsWith("torrent:") || File.Exists(x.Path)).Take(4).ToList();
        if (h.Count > 0) { var t = Ui.Text("Recent", "muted"); t.Margin = new(12, 0, 0, 4); _recent.Children.Add(t); }
        foreach (var x in h) { var r = Ui.Row(x.Title + (History.ResumeAt(x.Path) is > 0 and var p ? $"  ({Ui.Time(p)})" : ""), false, () => PlayFrom(x)); ((TextBlock)r.Content!).Own(); _recent.Children.Add(r); }
        if (h.Count > 0) _recent.Children.Add(Ui.Row("See all history", false, () => Do("history")));
    }

    void AddSub(string f) { S.SubsOn = true; Save(); P.AddSub(f); Toast("Added " + Path.GetFileName(f)); }
    public void PickSub(string id) { S.SubsOn = id != "no"; Save(); if (id != "no") P.Mpv.Set("sid", id); }

    async Task OnlineSubs()
    {
        var id = List.Current?.AddonId?.Split('/', 2); if (id == null) return;
        Toast("Looking for subtitles");
        var l = await Stremio.Subtitles(await AddonsPanel.Installed(S), id[0], id[1], default);
        if (l.Count == 0) { Toast("No online subtitles found"); return; }
        var p = Ui.Stack(1); var f = new Flyout { Placement = Avalonia.Controls.PlacementMode.Top, Content = new ScrollViewer { Content = p, MaxHeight = 400, Width = 290 } };
        foreach (var s in l.OrderByDescending(s => s.Lang.StartsWith(S.SubLang.Split(',')[0], StringComparison.OrdinalIgnoreCase)).ThenBy(s => s.Lang).Take(120))
            p.Children.Add(Ui.Row($"{s.Lang}  ·  {s.Addon}", false, () => { S.SubsOn = true; Save(); P.AddSub(s.Url, s.Lang); f.Hide(); }));
        f.ShowAt(_ccBtn);
    }

    // Captions

    public void StartCaptions()
    {
        if (List.Current is not { } c) return;
        _caps.Start(c.Source ?? c.Path, P.Duration, () => P.Time, S, Player.HeaderList(c));
    }
    bool IsCaption(Track t) => t.File != null && _capsFile != null && Path.GetFullPath(t.File) == Path.GetFullPath(_capsFile);

    void CaptionFile(string f)
    {
        _capsFile = f;
        if (!_capsTrackAdded) { _capsTrackAdded = true; P.AddSub(f, "Auto captions"); return; }
        if (P.Tracks().FirstOrDefault(IsCaption) is { } t) P.Mpv.Cmd("sub-reload", t.Id.ToString());
    }

    // Transport

    void Skip(double d) { if (P.Idle) return; P.SeekBy(d); Pop((d < 0 ? "Back " : "Forward ") + Math.Abs(d) + " s"); }
    public void SetVolume(double v, bool toast = true) { S.Volume = Math.Clamp(Math.Round(v), 0, S.VolumeMax); if (S.Volume > 0) S.Mute = false; _vol.Value = S.Volume; Save(); if (toast) Toast($"Volume {S.Volume:0}%"); }
    void SetSpeed(double v) { S.Speed = Math.Clamp(Math.Round(v, 2), .1, 8); Save(); Toast($"Speed {S.Speed:0.##}x"); }
    void ToggleFull() { if (_mini) { ToggleMini(); return; } if (WindowState == WindowState.FullScreen) WindowState = _before; else { _before = WindowState == WindowState.Minimized ? WindowState.Normal : WindowState; WindowState = WindowState.FullScreen; } }

    void Shot()
    {
        if (P.Idle) return;
        try { Directory.CreateDirectory(P.Mpv.Get("screenshot-dir") ?? "."); } catch { }
        P.Mpv.Cmd("screenshot", S.ShotSubs ? "subtitles" : "video"); Toast("Screenshot saved");
    }

    void Info()
    {
        if (P.Idle) return; string G(string n) => P.Mpv.Get(n) ?? "";
        Toast($"{G("video-codec")}  {G("width")}×{G("height")}  {(double.TryParse(G("container-fps"), out var f) ? f.ToString("0.##") : "?")} fps\n{G("audio-codec-name")}  {G("audio-params/channel-count")} ch\nDecoding: {(P.Hwdec is null or "" or "no" ? "processor" : "graphics card, " + P.Hwdec)}\nDropped frames {G("frame-drop-count")}");
    }

    // Sheets and pickers

    public void ShowSettings(string? section = null) { _settings ??= new SettingsPanel(this); if (section != null) { bool same = _settings.Current == section; _settings.Go(section); if (!same && Fx.IsShown(_sheet) && _sheetBox.Child == _settings) return; } Sheet(_settings); }
    void Sheet(Control c) { if (Fx.IsShown(_sheet) && _sheetBox.Child == c) { CloseSheet(); return; } _sheetBox.Child = c; Fx.Show(_sheet, true, "translateY(24px)", 240); LayWeb(); }
    public void CloseSheet() { Fx.Show(_sheet, false, "translateY(24px)", 180); LayWeb(); Focus(); }

    public async Task<List<string>> Pick(string title, bool many, IEnumerable<string> ext)
    { title = L.T(title);
        var r = await StorageProvider.OpenFilePickerAsync(new() { Title = title, AllowMultiple = many, FileTypeFilter = [new(title) { Patterns = ext.Select(x => "*" + x).ToList() }, FilePickerFileTypes.All] });
        return r.Select(x => x.TryGetLocalPath()).OfType<string>().ToList();
    }

    /// <summary>Links to the sites people watch on are pages, not media files.</summary>
    static bool IsPage(string t) => Uri.TryCreate(t, UriKind.Absolute, out var u) && u.Scheme == "https" && new[] { "youtube.com", "youtu.be", "osnplus.com" }.Any(h => u.Host == h || u.Host.EndsWith("." + h));

    async void OpenLink()
    {
        var box = new TextBox { PlaceholderText = "https://", Width = 380 };
        var f = new Flyout { Placement = Avalonia.Controls.PlacementMode.Center };
        void Go() { var t = box.Text?.Trim() ?? ""; if (Media.IsUrl(t) || Torrents.IsTorrent(t)) { f.Hide(); if (IsPage(t)) OpenWeb(t); else Open([t]); } else Toast("That isn't a link ToastiMedia can open"); }
        box.KeyDown += (_, e) => { if (e.Key == Key.Enter) { Go(); e.Handled = true; } };
        f.Content = Ui.Line(8, box, Ui.Btn("Play", Go, true)); f.ShowAt(_root);
        try { if (Clipboard != null && await Clipboard.TryGetTextAsync() is { } c && Media.IsUrl(c.Trim())) box.Text = c.Trim(); } catch { }
        box.Focus();
    }

    async void Paste()
    {
        try
        {
            if (Clipboard == null) return;
            var fs = (await Clipboard.TryGetFilesAsync())?.Select(x => x.TryGetLocalPath()).OfType<string>().ToList();
            if (fs is { Count: > 0 }) { Open(fs); return; }
            var t = (await Clipboard.TryGetTextAsync())?.Trim().Trim('"');
            if (t != null && IsPage(t)) OpenWeb(t); else if (t != null && (Media.IsUrl(t) || Torrents.IsTorrent(t) || File.Exists(t) || Directory.Exists(t))) Open([t]); else Toast("Nothing playable copied");
        }
        catch { }
    }

    async void SaveList()
    {
        if (List.Items.Count == 0) { Toast("The playlist is empty"); return; }
        var f = await StorageProvider.SaveFilePickerAsync(new() { Title = L.T("Save playlist"), SuggestedFileName = "playlist.m3u8", DefaultExtension = "m3u8", FileTypeChoices = [new(L.T("M3U playlist")) { Patterns = ["*.m3u8", "*.m3u"] }, new(L.T("XSPF playlist")) { Patterns = ["*.xspf"] }] });
        if (f?.TryGetLocalPath() is not { } p) return;
        try { Media.WriteList(p, List.Items); Toast("Playlist saved"); } catch (Exception e) { Toast("Couldn't save: " + e.Message); }
    }

    // Playlist editing

    void UpdateCount() => _count.Text = List.Items.Count == 0 ? "" : List.Items.Count.ToString();
    void Refilter() { var q = _filter.Text?.Trim(); _items.ItemsSource = string.IsNullOrEmpty(q) ? List.Items : List.Items.Where(i => i.Title.Contains(q, StringComparison.OrdinalIgnoreCase) || i.Path.Contains(q, StringComparison.OrdinalIgnoreCase)).ToList(); }
    List<MediaItem> Picked() => _items.SelectedItems?.OfType<MediaItem>().ToList() ?? [];
    void RemoveItems() { foreach (var m in Picked()) { if (m == List.Current) { NotePos(); P.Stop(); List.Select(null, false); } List.Items.Remove(m); } if (!string.IsNullOrEmpty(_filter.Text)) Refilter(); }
    void ClearList() { _playVer++; NotePos(); P.Stop(); Tor.EndStream(); List.Clear(); _filter.Text = ""; Refresh(); }
    void MoveItems(int d)
    {
        var p = Picked().OrderBy(m => List.Items.IndexOf(m) * -d).ToList();
        foreach (var m in p) { int i = List.Items.IndexOf(m), j = i + d; if (j < 0 || j >= List.Items.Count) return; List.Items.Move(i, j); }
        foreach (var m in p) if (_items.SelectedItems?.Contains(m) == false) _items.SelectedItems.Add(m);
    }
    void Sort(Func<MediaItem, string> by) { var l = List.Items.OrderBy(by, Media.Natural).ToList(); for (int i = 0; i < l.Count; i++) { int k = List.Items.IndexOf(l[i]); if (k != i) List.Items.Move(k, i); } }
    void ShowInFolder() { if (_items.SelectedItem is MediaItem { IsLocal: true } m) try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe")) { ArgumentList = { "/select,", m.Path } }); } catch { } }
    void ListKeys(object? _, KeyEventArgs e)
    {
        if (e.Key == Key.Delete) { RemoveItems(); e.Handled = true; }
        else if (e.Key == Key.Enter && _items.SelectedItem is MediaItem m) { Play(m); e.Handled = true; }
        else if (e.KeyModifiers == KeyModifiers.Alt && e.Key is Key.Up or Key.Down) { MoveItems(e.Key == Key.Up ? -1 : 1); e.Handled = true; }
    }

    // Input

    void Keys(object? _, KeyEventArgs e)
    {
        if (_settings?.CaptureKey(e) == true) { e.Handled = true; return; }
        var f = FocusManager?.GetFocusedElement();
        if (e.Key == Key.Escape)
        {
            if (Fx.IsShown(_sheet)) CloseSheet(); else if (WindowState == WindowState.FullScreen) ToggleFull(); else if (Fx.IsShown(_side)) Do("playlist"); else return;
            e.Handled = true; return;
        }
        if (f is TextBox) return;
        string k = Ui.KeyName(e);
        bool nav = e.Key is Key.Up or Key.Down or Key.Left or Key.Right or Key.PageUp or Key.PageDown or Key.Space or Key.Enter or Key.Back;
        if (nav && (Fx.IsShown(_sheet) || f is ListBoxItem or ListBox && e.Key is not (Key.Left or Key.Right or Key.Space))) return;
        if (_byKey.TryGetValue(k, out var a)) { Do(a.Id); e.Handled = true; }
    }

    void Wheel(object? _, PointerWheelEventArgs e)
    {
        var what = e.KeyModifiers.HasFlag(KeyModifiers.Control) ? S.WheelCtrl : e.KeyModifiers.HasFlag(KeyModifiers.Shift) ? S.WheelShift : S.Wheel;
        if (e.Handled || what == "off" || Fx.IsShown(_sheet)) return;
        double d = (e.Delta.Y != 0 ? e.Delta.Y : e.Delta.X) * (S.WheelInvert ? -1 : 1); if (Math.Abs(d) < .01) return;
        int up = Math.Sign(d);
        switch (what)
        {
            case "seek": Skip(up * S.SkipShort); break;
            case "speed": SetSpeed(S.Speed + up * .1); break;
            case "zoom": Do(up > 0 ? "zoomin" : "zoomout"); break;
            case "switch": if (Environment.TickCount64 - _wheelAt > 350) { _wheelAt = Environment.TickCount64; Do(up > 0 ? "previous" : "next"); } break;
            default: SetVolume(S.Volume + up * 5); break;
        }
        e.Handled = true;
    }

    long _wheelAt;

    void Press(object? sender, PointerPressedEventArgs e)
    {
        var p = e.GetCurrentPoint(this).Properties; Focus();
        var other = p.PointerUpdateKind switch { PointerUpdateKind.MiddleButtonPressed => S.MiddleClick, PointerUpdateKind.RightButtonPressed => S.RightClick, PointerUpdateKind.XButton1Pressed => S.SideBack, PointerUpdateKind.XButton2Pressed => S.SideForward, _ => null };
        if (other != null) { if (other != "off") { e.Handled = true; Do(other); } return; }
        if (!p.IsLeftButtonPressed) return;
#if TESTHOOK
        Console.WriteLine($"press n={e.ClickCount} t={e.Timestamp % 100000} acted={_clickActed}");
#endif
        if (e.ClickCount == 2)
        {
            // A slow double click has already paused by now, so put that back.
            _clickVer++; _pressed = false; if (_clickActed && sender == _stage) Do("play"); _clickActed = false;
            if (S.DoubleClick != "off") Do(S.DoubleClick); return; }
        _press = e.GetPosition(this); _pressed = true; _dragged = false; _pressArgs = e; _clickActed = false;
    }
    PointerPressedEventArgs? _pressArgs; bool _clickActed;

    void MaybeDrag(PointerEventArgs e)
    {
        if (!_pressed || _dragged || !S.DragWindow || WindowState == WindowState.FullScreen || _pressArgs == null) return;
        var d = e.GetPosition(this) - _press; if (Math.Abs(d.X) + Math.Abs(d.Y) < 8) return;
        _dragged = true; _pressed = false; BeginMoveDrag(_pressArgs);
    }

    void Release(object? sender, PointerReleasedEventArgs e)
    {
        if (!_pressed) return; _pressed = false;
        if (sender != _stage || S.Click != "pause") return;
        // Wait to see whether this becomes a double click before pausing.
        int v = ++_clickVer; if (S.DoubleClick == "off") Do("play"); else DispatcherTimer.RunOnce(() => { if (v == _clickVer) { _clickActed = true; Do("play"); } }, TimeSpan.FromMilliseconds(230));
    }

    // Frame of state to screen

    void Hover(double? t)
    {
        if (t is not { } x || P.Duration <= 0) { _hover.IsVisible = false; return; }
        bool pic = S.Thumbnails && !_mini && P.HasVideo && List.Current is { IsLocal: true };
        _hoverImg.IsVisible = pic;
        var ch = _seek.Chapters.LastOrDefault(c => c.Time <= x); _hoverText.Text = Ui.Time(x) + (ch != null && _seek.Chapters.Count > 1 ? "  " + ch.Title : "");
        // The measured size includes the margin, so the last position has to be cleared first.
        _hover.IsVisible = true; _hover.Margin = default; _hover.Measure(Size.Infinity);
        var o = _seek.TranslatePoint(new(x / P.Duration * _seek.Bounds.Width, 0), _root) ?? default; double w = _hover.DesiredSize.Width;
        _hover.Margin = new(Math.Clamp(o.X - w / 2, 8, Math.Max(8, _root.Bounds.Width - w - 8)), 0, 0, _root.Bounds.Height - o.Y + 6);
        if (pic) _thumbs.Request(List.Current!.Path, x);
    }

    void Controls(bool show)
    {
        if (show == Fx.IsShown(_bar)) return;
        Fx.Show(_bar, show, "translateY(40px)", 240); Fx.Show(_top, show, "translateY(-24px)", 240);
        if (!show) _hover.IsVisible = false;
        Cursor = show ? Cursor.Default : new Cursor(StandardCursorType.None); LiftSubs();
    }

    void LiftSubs()
    {
        double lift = S.SubLift && Fx.IsShown(_bar) && Bounds.Height > 0 && !P.Idle ? 100 - (_bar.Bounds.Height - 6) / Math.Max(1, _root.Bounds.Height) * 100 : 150;
        P.SetSubPos(Math.Min(S.SubPos, lift));
    }

    void Tick()
    {
        bool idle = P.Idle && !_loadingFile;
        if (!idle && !_hidden && WindowState != WindowState.Minimized && Fx.IsShown(_bar))
        {
            double t = P.Time, d = P.Duration;
            _seek.Position = t; _seek.Duration = d; _seek.Cached = List.Current?.IsLocal == false ? P.CacheTime : 0; _seek.Playing = !P.Paused; _seek.InvalidateVisual();
            _time.Text = Ui.Time(t); _dur.Text = S.ShowRemaining ? "-" + Ui.Time(d - t) : Ui.Time(d);
        }
        bool busy = idle || P.Paused || Fx.IsShown(_side) || Fx.IsShown(_sheet) || _bar.IsPointerOver || _top.IsPointerOver || new[] { _ccBtn, _audBtn, _spdBtn }.Any(b => b.Flyout?.IsOpen == true);
        if (!busy && Environment.TickCount64 - _lastMove > S.HideDelay * 1000) Controls(false); else if (busy) Controls(true);
        if (!idle && !P.Paused && (DateTime.UtcNow - _lastNote).TotalSeconds > 15) { _lastNote = DateTime.UtcNow; if (S.RememberHistory && List.Current is { Private: false } c && P.Duration > 0 && !_loadingFile) History.Note(c.Path, c.Title, P.Time, P.Duration); }
        PushRemote(); PushShell(); CheckSleep(); CheckPop();
    }

    void Refresh()
    {
        bool idle = P.Idle && !_loadingFile;
        Fx.Show(_idle, idle, "scale(1.02)", 260);
        if (idle) { _title.Text = "ToastiMedia"; Title = "ToastiMedia"; _seek.Duration = _seek.Position = 0; _seek.Chapters = []; _time.Text = _dur.Text = "0:00"; }
        _seek.A = P.LoopA; _seek.B = P.LoopB; if (!idle) _seek.Chapters = P.Chapters(); _seek.InvalidateVisual();
        SetIcon(_play, idle || P.Paused ? Icons.Play : Icons.Pause, 26);
        SetIcon(_volBtn, S.Mute || S.Volume < 1 ? Icons.Mute : S.Volume < 50 ? Icons.VolLow : Icons.Vol);
        _loopBtn.Classes.Set("on", S.Loop != "off"); _shufBtn.Classes.Set("on", S.Shuffle); _ccBtn.Classes.Set("on", S.SubsOn && P.Tracks().Any(t => t.Type == "sub" && t.Selected));
        ToolTip.SetTip(_loopBtn, S.Loop switch { "all" => "Looping playlist", "one" => "Looping this file", _ => "Loop" });
        _spdBtn.Content = S.Speed.ToString("0.##") + "x"; _busy.IsVisible = P.Buffering || _loadingFile && List.Current?.IsLocal == false;
    }

    readonly Dictionary<Button, string> _icons = new();
    void SetIcon(Button b, string i, double size = 20) { if (_icons.GetValueOrDefault(b) == i) return; _icons[b] = i; b.Content = Icons.Of(i, size); }
}
