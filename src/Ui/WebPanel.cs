using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Threading;
using Microsoft.Web.WebView2.Core;

namespace ToastiMedia;

/// <summary>A one-page browser using the Edge engine that comes with Windows. Nothing of it runs until it is opened, and closing it frees its memory.</summary>
public sealed class WebPanel : UserControl
{
    sealed class Host : NativeControlHost
    {
        public nint Handle; public event Action? Made;
        protected override IPlatformHandle CreateNativeControlCore(IPlatformHandle parent) { var h = base.CreateNativeControlCore(parent); Handle = h.Handle; Dispatcher.UIThread.Post(() => Made?.Invoke()); return h; }
        protected override void DestroyNativeControlCore(IPlatformHandle c) { Handle = 0; base.DestroyNativeControlCore(c); }
    }

    readonly MainWindow _w; readonly Host _host = new(); readonly Border _bar; readonly TextBox _box = new() { PlaceholderText = "Address, or search YouTube" };
    readonly TextBlock _msg = Ui.Text("", "hint"); readonly StackPanel _fail; readonly DispatcherTimer _poll = new() { Interval = TimeSpan.FromSeconds(1) };
    CoreWebView2Controller? _c; string _want; bool _dead, _busy, _ended; double _resume; DateTime _noted;
    static CoreWebView2Environment? _env;
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern short GetKeyState(int k);

    public string Url { get; private set; } = ""; public string PageTitle { get; private set; } = "";
    public double Time { get; private set; } public double Length { get; private set; } public bool Paused { get; private set; } = true; public bool HasVideo { get; private set; }
    public bool Full { get; private set; }
    public event Action? FullChanged, VideoEnded;

    public WebPanel(MainWindow w, string url)
    {
        _w = w; _want = url; _resume = ResumeFor(url);
        void Go() { var t = _box.Text?.Trim() ?? ""; if (t != "") Navigate(Address(t)); }
        _box.KeyDown += (_, e) => { if (e.Key == Key.Enter) { Go(); e.Handled = true; } }; _box.GotFocus += (_, _) => Dispatcher.UIThread.Post(_box.SelectAll);
        var left = Ui.Line(2, Ui.Icon(Icons.ArrowL, "Back", () => { if (_c?.CoreWebView2.CanGoBack == true) _c.CoreWebView2.GoBack(); }), Ui.Icon(Icons.Loop, "Reload", () => _c?.CoreWebView2.Reload(), 17), Ui.Btn("YouTube", () => Navigate("https://www.youtube.com/")), Ui.Btn("OSN+", () => Navigate("https://osnplus.com/")));
        var right = Ui.Line(2, Ui.Icon(Icons.Plus, "Add this page to the queue", Queue), Ui.Icon(Icons.List, "Queue", () => w.Do("playlist")), Ui.Icon(Icons.Clock, "History", () => w.Do("history")), Ui.Icon(Icons.Gear, "Browser settings", () => w.ShowSettings("Browser"), 17), Ui.Icon(Icons.Close, "Close browser", w.CloseWeb, 14));
        _box.Margin = new(10, 0); _box.VerticalAlignment = VerticalAlignment.Center;
        _bar = new Border { Padding = new(8, 4), Child = new Grid { ColumnDefinitions = new("Auto,*,Auto"), Children = { left, _box.At(1), right.At(2) } } }.Res(Border.BackgroundProperty, "TSurface");
        _fail = Ui.Stack(12, _msg); _fail.HorizontalAlignment = HorizontalAlignment.Center; _fail.VerticalAlignment = VerticalAlignment.Center; _fail.IsVisible = false;
        Content = new Grid { RowDefinitions = new("Auto,*"), Children = { _bar, _host.At(0, 1), _fail.At(0, 1) } }.Res(Panel.BackgroundProperty, "TBg");
        _host.Made += () => _ = Start(); _host.SizeChanged += (_, _) => Fit(); _poll.Tick += (_, _) => _ = Poll();
    }

    /// <summary>The page area is a real Windows control that always draws on top, so it steps aside for menus and sheets.</summary>
    public bool Covered { set { _host.IsVisible = !value && !_fail.IsVisible; if (_c != null) _c.IsVisible = !value; } }
    bool _compact;
    public bool Compact { set { _bar.IsVisible = !value && !Full; if (_compact != value) { _compact = value; _ = Poll(); } } }

    static string Address(string t)
    {
        if (Uri.TryCreate(t, UriKind.Absolute, out var u) && u.Scheme is "http" or "https") return t;
        if (!t.Contains(' ') && t.Contains('.') && Uri.TryCreate("https://" + t, UriKind.Absolute, out _)) return "https://" + t;
        return "https://www.youtube.com/results?search_query=" + Uri.EscapeDataString(t);
    }

    static double ResumeFor(string url) => IsYouTube(url) && !url.Contains("&t=") && !url.Contains("?t=") ? History.ResumeAt("web:" + Clean(url)) : 0;
    static bool IsYouTube(string url) => Uri.TryCreate(url, UriKind.Absolute, out var u) && (u.Host == "youtube.com" || u.Host.EndsWith(".youtube.com")) && u.AbsolutePath == "/watch";
    /// <summary>One YouTube video has many addresses. Keep only the part that names it.</summary>
    public static string Clean(string url)
    {
        if (!IsYouTube(url))
        {
            // Leave sign-in keys out of anything that gets saved.
            if (!Uri.TryCreate(url, UriKind.Absolute, out var u)) return url; string[] bad = ["token", "auth", "key", "sig", "session", "sid", "code", "pass", "secret", "jwt", "state", "email"];
            var q = string.Join('&', u.Query.TrimStart('?').Split('&').Where(p => p != "" && !bad.Any(b => p.Split('=')[0].Contains(b, StringComparison.OrdinalIgnoreCase))));
            return u.GetLeftPart(UriPartial.Path) + (q == "" ? "" : "?" + q) + (u.Fragment.Contains('=') ? "" : u.Fragment);
        }
        var v = new Uri(url).Query.TrimStart('?').Split('&').FirstOrDefault(x => x.StartsWith("v=")); return v == null ? url : "https://www.youtube.com/watch?" + v;
    }

    async Task Start()
    {
        if (_dead || _busy || _host.Handle == 0) return; _busy = true;
        try
        {
            if (_env == null) Extensions.ApplyUpdates();
            _env ??= await CoreWebView2Environment.CreateAsync(null, Path.Combine(Settings.Dir, "browser"), new CoreWebView2EnvironmentOptions { AreBrowserExtensionsEnabled = true });
            var c = await _env.CreateCoreWebView2ControllerAsync(_host.Handle); if (_dead) { c.Close(); return; }
            _c?.Close(); _c = c; var v = c.CoreWebView2; var t = Color.Parse(Themes.Current.Bg); c.DefaultBackgroundColor = System.Drawing.Color.FromArgb(t.R, t.G, t.B);
            var s = v.Settings; s.AreHostObjectsAllowed = false; s.IsWebMessageEnabled = false; s.AreDevToolsEnabled = false; s.IsStatusBarEnabled = false;
            v.SourceChanged += (_, _) => { Url = v.Source; if (!_box.IsFocused) _box.Text = Url; _ended = false; };
            v.DocumentTitleChanged += (_, _) => PageTitle = v.DocumentTitle;
            v.ContainsFullScreenElementChanged += (_, _) => { Full = v.ContainsFullScreenElement; _bar.IsVisible = !Full && !_w.IsMini; FullChanged?.Invoke(); };
            // The page has the keyboard while it is in use, so the app's own two window shortcuts are picked out here.
            c.AcceleratorKeyPressed += (_, e) =>
            {
                if (e.KeyEventKind != CoreWebView2KeyEventKind.KeyDown || (GetKeyState(0x11) & 0x8000) == 0) return;
                var act = e.VirtualKey switch { 'W' => "browser", 'M' => "mini", _ => null }; if (act == null) return;
                e.Handled = true; Dispatcher.UIThread.Post(() => _w.Do(act));
            };
            v.NewWindowRequested += (_, e) =>
            {
                // Sign-in pop-ups need a real window. Ordinary "open in new tab" links stay on this page, and pop-ups nobody clicked for are dropped.
                if (e.IsUserInitiated && e.WindowFeatures.HasSize) return; e.Handled = true; if (e.IsUserInitiated && Media.IsUrl(e.Uri)) v.Navigate(e.Uri);
            };
            v.ProcessFailed += (_, e) => { if (e.ProcessFailedKind == CoreWebView2ProcessFailedKind.BrowserProcessExited) { _env = null; Dispatcher.UIThread.Post(() => Fail("The browser stopped. Close it and open it again.")); } };
            Fit(); await SyncExtensions(); v.Navigate(_want); _poll.Start(); if (_w.S.Updates != "off") _ = Extensions.FetchUpdates(_w.S.WebExtensions);
        }
        catch (WebView2RuntimeNotFoundException) { Fail("This PC doesn't have Microsoft's WebView2, which the browser needs. It's a free download from Microsoft."); _fail.Children.Add(Ui.Btn("Open Microsoft's page", () => MainWindow.OpenPage("https://developer.microsoft.com/microsoft-edge/webview2/"), true)); }
        catch (Exception e) { Fail("The browser couldn't start: " + e.Message); }
        finally { _busy = false; }
    }

    void Fail(string t) { _msg.Text = t; _fail.IsVisible = true; _host.IsVisible = false; _poll.Stop(); }
    void Fit() { if (_c == null) return; double k = TopLevel.GetTopLevel(this)?.RenderScaling ?? 1; _c.Bounds = new(0, 0, (int)Math.Round(_host.Bounds.Width * k), (int)Math.Round(_host.Bounds.Height * k)); }

    public void Navigate(string url) { _want = url; _resume = ResumeFor(url); _ended = false; if (_c != null) _c.CoreWebView2.Navigate(url); }
    void Queue() { if (Url == "") return; _w.QueueWeb(Clean(Url), PageTitle); }

    /// <summary>Reads the page's largest video once a second. Works on any site and needs nothing from the page.</summary>
    async Task Poll()
    {
        if (_c == null || _dead) return;
        try
        {
            // In the mini player only the video matters, so the rest of the page is hidden while it is small.
            await Js(_compact ? "v.dataset.tm=1;if(!document.getElementById('tm-mini')){const s=document.createElement('style');s.id='tm-mini';s.textContent='html{overflow:hidden!important;background:#000!important}body *{visibility:hidden!important}video[data-tm]{visibility:visible!important;position:fixed!important;inset:0!important;width:100vw!important;height:100vh!important;object-fit:contain!important;z-index:2147483647!important}';document.head.append(s)}" : "document.getElementById('tm-mini')?.remove()"); if (_c == null || _dead) return;
            var r = await _c.CoreWebView2.ExecuteScriptAsync("(()=>{const v=[...document.querySelectorAll('video')].sort((a,b)=>b.clientWidth-a.clientWidth)[0];return v&&v.duration?[v.currentTime,isFinite(v.duration)?v.duration:0,v.paused,v.ended,!!document.querySelector('.ad-showing')]:null})()");
            if (_dead) return; using var j = JsonDocument.Parse(r); HasVideo = j.RootElement.ValueKind == JsonValueKind.Array; if (!HasVideo) { Paused = true; Time = Length = 0; return; }
            var a = j.RootElement; bool ad = a[4].GetBoolean(); Paused = a[2].GetBoolean(); if (ad) return; Time = a[0].GetDouble(); Length = a[1].GetDouble();
            if (_resume > 0 && Length > _resume) { var t = _resume; _resume = 0; if (Time < t - 5) { await Js($"v.currentTime={t.ToString(System.Globalization.CultureInfo.InvariantCulture)}"); return; } }
            if (a[3].GetBoolean()) { if (!_ended) { _ended = true; Note(0); VideoEnded?.Invoke(); } return; }
            _ended = false; if (!Paused && (DateTime.UtcNow - _noted).TotalSeconds > 10) Note(Time);
        }
        catch { }
    }

    /// <summary>Only pages where something played count as history.</summary>
    void Note(double at)
    {
        _noted = DateTime.UtcNow; if (!_w.S.WebHistory || !_w.S.RememberHistory || !HasVideo || Length < 30) return;
        var t = PageTitle.EndsWith(" - YouTube") ? PageTitle[..^10] : PageTitle; History.Note("web:" + Clean(Url), t, at, Length);
    }

    Task Js(string body) => _c == null ? Task.CompletedTask : _c.CoreWebView2.ExecuteScriptAsync("(()=>{const v=[...document.querySelectorAll('video')].sort((a,b)=>b.clientWidth-a.clientWidth)[0];if(v){" + body + "}})()");
    public void Toggle() => _ = Js("v.paused?v.play():v.pause()");
    public void Pause() => _ = Js("v.pause()");
    public void Skip(double d) => _ = Js($"v.currentTime+={d.ToString(System.Globalization.CultureInfo.InvariantCulture)}");
    public void SeekTo(double t) => _ = Js($"v.currentTime={t.ToString(System.Globalization.CultureInfo.InvariantCulture)}");

    // Extensions

    /// <summary>Makes the loaded extensions match the settings.</summary>
    public async Task<string?> SyncExtensions()
    {
        if (_c == null) return null; string? err = null; var p = _c.CoreWebView2.Profile;
        var want = _w.S.WebExtensions.Where(i => Extensions.All.Any(d => d.Id == i)).Select(Extensions.Folder).Concat(_w.S.WebOwnExtensions).Where(f => File.Exists(Path.Combine(f, "manifest.json"))).ToList();
        var known = _w.S.WebExtensionIds; var have = await p.GetBrowserExtensionsAsync();
        foreach (var f in want)
        {
            if (known.TryGetValue(f, out var id) && have.FirstOrDefault(x => x.Id == id) is { } on) { if (!on.IsEnabled) await on.EnableAsync(true); continue; }
            try { known[f] = (await p.AddBrowserExtensionAsync(f)).Id; } catch (Exception e) { err = e.Message; }
        }
        foreach (var (f, id) in known.ToList()) if (!want.Contains(f)) { try { if (have.FirstOrDefault(x => x.Id == id) is { } x) await x.RemoveAsync(); } catch { } known.Remove(f); }
        _w.Save(); return err;
    }

    public async Task ClearData() { if (_c != null) await _c.CoreWebView2.Profile.ClearBrowsingDataAsync(); }
#if TESTHOOK
    public async Task<string> Eval(string js) => _c == null ? "none" : await _c.CoreWebView2.ExecuteScriptAsync(js);
    public async Task<string> Exts() => _c == null ? "none" : string.Join("; ", (await _c.CoreWebView2.Profile.GetBrowserExtensionsAsync()).Select(x => x.Name + "=" + x.IsEnabled));
    public async Task Snap(string f) { using var s = File.Create(f); await _c!.CoreWebView2.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png, s); }
#endif

    public void Shut() { if (HasVideo && Time > 0) Note(Time); _dead = true; _poll.Stop(); try { _c?.Close(); } catch { } _c = null; }
}
