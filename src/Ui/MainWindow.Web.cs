using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;

namespace ToastiMedia;

/// <summary>The mini browser, and the queue and history it shares with the player.</summary>
public sealed partial class MainWindow
{
    WebPanel? _web; HistoryPanel? _hist; bool _webFull; WindowState _webWas; string _lastPage = "";
    public bool IsMini => _mini; public bool WebOpen => _web != null;
    sealed record Saved(string Path, string Title); sealed record Session(List<Saved> Items, int At, string Page);
    static string SessionFile => Path.Combine(Settings.Dir, "session.json");

    public void OpenWeb(string? url = null)
    {
        url ??= S.WebLast && _lastPage != "" ? _lastPage : "https://www.youtube.com/";
        if (_web != null) { CloseSheet(); _web.Navigate(url); return; }
        NotePos(); P.Pause(true); CloseSheet(); if (Fx.IsShown(_side)) Do("playlist");
        _web = new WebPanel(this, url); _web.FullChanged += WebFull; _web.VideoEnded += WebEnded; _shell.Children.Add(_web); LayWeb();
    }

    public void CloseWeb()
    {
        if (_web is not { } w) return; if (w.Url != "") _lastPage = WebPanel.Clean(w.Url);
        w.Shut(); _shell.Children.Remove(w); _web = null; LayWeb(); if (_webFull) { _webFull = false; WindowState = _webWas; } SaveSession(); FillRecent(); Refresh(); Focus();
    }

    public async Task<string?> SyncWeb() => _web == null ? null : await _web.SyncExtensions();
    public void ClearWeb()
    {
        _lastPage = ""; if (_web != null) { _ = _web.ClearData(); return; }
        try { var d = Path.Combine(Settings.Dir, "browser"); if (Directory.Exists(d)) Directory.Delete(d, true); S.WebExtensionIds.Clear(); Save(); } catch { Toast("Open the browser first, then clear it"); }
    }

    void LayWeb()
    {
        _webBack.IsVisible = _web != null; if (_web == null) return; bool sheet = Fx.IsShown(_sheet), side = Fx.IsShown(_side) && !_web.Full; double k = S.UiScale;
        // The queue sits beside the page when there is room for both.
        double q = side ? (_side.Width + 24) * k : 0; bool room = Bounds.Width - q > 380;
        _web.Margin = new(0, _web.Full ? 0 : 36 * k, room ? q : 0, 0); _web.Compact = _mini; _web.Covered = sheet || side && !room; _web.IsVisible = !(sheet || side && !room);
    }

    void WebFull()
    {
        if (_web == null) return;
        if (_web.Full && !_webFull) { _webWas = WindowState; _webFull = true; WindowState = WindowState.FullScreen; } else if (!_web.Full && _webFull) { _webFull = false; WindowState = _webWas; }
        LayWeb();
    }

    void WebEnded()
    {
        if (_sleepAtEnd) { _sleepAtEnd = false; return; }
        // Only the queue moves on. Browsing by itself is left to the site.
        if (S.AutoNext && List.Current is { IsWeb: true } && List.Next(S.Shuffle, S.Loop, true) is { } m) Play(m);
    }

    public void QueueWeb(string url, string title)
    {
        var t = title.EndsWith(" - YouTube") ? title[..^10] : title; var m = Media.Item("web:" + url, t);
        if (List.Items.Any(i => i.Path == m.Path)) return; List.Items.Add(m); if (List.Current == null || _web != null && !List.Current.IsWeb && P.Idle) List.Select(m, false); SaveSession();
    }

    public void PlayFrom(HistoryEntry h) { var m = List.Items.FirstOrDefault(i => i.Path == h.Path); if (m == null) List.Items.Add(m = Media.Item(h.Path, h.Title)); Play(m); }

    /// <summary>Buttons, media keys and the phone go to the page while the browser is open.</summary>
    bool WebDo(string id)
    {
        if (_web == null) return false;
        switch (id)
        {
            case "play": _web.Toggle(); return true;
            case "back": _web.Skip(-S.SkipShort); return true; case "forward": _web.Skip(S.SkipShort); return true;
            case "backlong": _web.Skip(-S.SkipLong); return true; case "forwardlong": _web.Skip(S.SkipLong); return true;
            case "stop": CloseWeb(); return true;
            default: return false;
        }
    }

    // Queue between runs

    void SaveSession()
    {
        try
        {
            if (!_opened) return; if (!S.KeepQueue && !S.KeepLast && !S.WebLast) { File.Delete(SessionFile); return; }
            var cur = List.Current; var items = S.KeepQueue ? List.Items.Take(5000).ToList() : S.KeepLast && cur != null ? [cur] : [];
            // Addon links carry short-lived addresses and headers, so they aren't kept.
            items.RemoveAll(i => i.Private);
            var page = S.WebLast ? _web is { Url: not "" } w ? WebPanel.Clean(w.Url) : _lastPage : "";
            Settings.WriteSafe(SessionFile, JsonSerializer.Serialize(new Session(items.Select(i => new Saved(i.Path, i.Title)).ToList(), S.KeepLast && cur != null ? items.IndexOf(cur) : -1, page)));
        }
        catch { }
    }

    void LoadSession()
    {
        try
        {
            var s = JsonSerializer.Deserialize<Session>(File.ReadAllText(SessionFile)); if (s == null) return; if (S.WebLast && s.Page.StartsWith("https://")) _lastPage = s.Page;
            if (Program.Args.Length > 0) return; foreach (var i in s.Items) List.Items.Add(Media.Item(i.Path, i.Title));
            if (s.At >= 0 && s.At < List.Items.Count) { List.Select(List.Items[s.At], false); _items.SelectedItem = List.Current; Toast("Press play to continue " + List.Current!.Title); }
        }
        catch { }
    }
}
