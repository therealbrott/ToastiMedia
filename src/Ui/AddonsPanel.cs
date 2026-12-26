using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;

namespace ToastiMedia;

/// <summary>Browses and plays from Stremio addons the user installed.</summary>
public sealed class AddonsPanel : UserControl
{
    readonly MainWindow _w; Settings S => _w.S;
    static readonly Dictionary<string, Addon> Cache = new();
    readonly ContentControl _body = new();
    readonly ComboBox _cats = new() { MinWidth = 220 }; readonly TextBox _q = new() { PlaceholderText = "Search", Width = 240 };
    readonly WrapPanel _grid = new() { Margin = new(18, 4, 18, 24) }; readonly TextBlock _status = Ui.Text("", "muted"); readonly Button _more; readonly ScrollViewer _browse;
    List<Addon> _addons = []; List<Catalog> _list = []; CancellationTokenSource _cts = new(); int _shown;

    const string Cinemeta = "https://v3-cinemeta.strem.io/manifest.json", OpenSubs = "https://opensubtitles-v3.strem.io/manifest.json";

    public AddonsPanel(MainWindow w)
    {
        _w = w; _more = Ui.Btn("Show more", () => _ = Load(_shown)); _more.HorizontalAlignment = HorizontalAlignment.Center; _more.Margin = new(0, 0, 0, 24); _more.IsVisible = false; _status.Margin = new(24, 6); _status.TextWrapping = TextWrapping.Wrap;
        _browse = new ScrollViewer { Content = Ui.Stack(0, _status, _grid, _more) };
        var close = Ui.Icon(Icons.Close, "Close addons", w.CloseSheet, 14);
        var bar = new Grid { ColumnDefinitions = new("*,Auto"), Margin = new(20, 14, 10, 10), Children = { Ui.Line(10, _cats, _q), Ui.Line(6, Ui.Btn("Manage addons", Manage), close).At(1) } };
        Content = new Grid { RowDefinitions = new("Auto,*"), Children = { bar, _body.At(0, 1) } };
        _cats.SelectionChanged += (_, _) => { if (_cats.SelectedIndex >= 0) { _body.Content = _browse; _ = Load(0); } };
        _status.PropertyChanged += (_, e) => { if (e.Property == TextBlock.TextProperty) _status.IsVisible = !string.IsNullOrEmpty(_status.Text); };
        var d = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(450) }; d.Tick += (_, _) => { d.Stop(); _body.Content = _browse; _ = Load(0); }; _q.TextChanged += (_, _) => { d.Stop(); d.Start(); };
        _ = Refresh();
    }

    public static async Task<List<Addon>> Installed(Settings s)
    {
        var all = await Task.WhenAll(s.Addons.ToList().Select(async u => { lock (Cache) if (Cache.TryGetValue(u, out var c)) return c; try { var a = await Stremio.Fetch(u); lock (Cache) Cache[u] = a; return a; } catch { return null; } }));
        return all.OfType<Addon>().ToList();
    }

    async Task Refresh()
    {
        _addons = await Installed(S); _list = _addons.SelectMany(a => a.Catalogs).Where(c => c.NeedsExtra is null or "search").ToList();
        _cats.ItemsSource = _list.Select(c => c.ToString() + (_addons.Count(a => a.Catalogs.Count > 0) > 1 ? $" ({c.Addon.Name})" : "")).ToList(); _cats.IsVisible = _q.IsVisible = _list.Count > 0;
        if (_list.Count == 0) Manage(); else _cats.SelectedIndex = Math.Max(0, _list.FindIndex(c => c.NeedsExtra == null));
    }

    CancellationToken Fresh() { _cts.Cancel(); _cts = new(); return _cts.Token; }

    async Task Load(int skip)
    {
        if (_cats.SelectedIndex < 0 || _cats.SelectedIndex >= _list.Count) return; var c = _list[_cats.SelectedIndex]; var q = _q.Text?.Trim() ?? "";
        if (skip == 0) { _grid.Children.Clear(); _shown = 0; } _more.IsVisible = false; var ct = Fresh();
        if (q != "" && !c.Search) { c = _list.FirstOrDefault(x => x.Search && x.Type == c.Type) ?? _list.FirstOrDefault(x => x.Search)!; if (c == null) { _status.Text = "Your addons don't support search."; return; } }
        if (q == "" && c.NeedsExtra == "search") { _status.Text = "Type something to search this catalog."; return; }
        _status.Text = "Loading";
        try
        {
            var l = await Stremio.Browse(c, q, skip, ct); if (ct.IsCancellationRequested) return;
            _status.Text = l.Count == 0 && skip == 0 ? (q == "" ? "This catalog is empty." : $"Nothing found for “{q}”.") : ""; foreach (var m in l) _grid.Children.Add(Card(m, ct));
            _shown += l.Count; _more.IsVisible = c.Skip && l.Count >= 20;
        }
        catch (Exception) { if (!ct.IsCancellationRequested) _status.Text = $"{c.Addon.Name} couldn't be reached. Check your connection and try again."; }
    }

    Control Card(MetaCard m, CancellationToken ct)
    {
        var img = new Image { Stretch = Stretch.UniformToFill, Opacity = 0 }; var box = new Border { Width = 140, Height = 206, ClipToBounds = true, Child = img }.Res(Border.BackgroundProperty, "TRaise").Res(Border.CornerRadiusProperty, "TRadiusS");
        if (m.Poster != null) _ = Pic(img, m.Poster, 280, ct);
        var b = new Button { Width = 152, Margin = new(0, 0, 8, 10), Content = Ui.Stack(3, box, new TextBlock { Text = m.Name, FontSize = 13, TextTrimming = TextTrimming.CharacterEllipsis }.Own(), Ui.Text(m.Year ?? "", "hint")) }.Cls("card");
        Avalonia.Automation.AutomationProperties.SetName(b, m.Name); b.Click += (_, _) => _ = Detail(m); return b;
    }

    static async Task Pic(Image img, string url, int w, CancellationToken ct)
    {
        try { var b = await Stremio.Image(url, w, ct); if (b == null || ct.IsCancellationRequested) return; if (Fx.On) img.Transitions = [new Avalonia.Animation.DoubleTransition { Property = Visual.OpacityProperty, Duration = Fx.Ms(260) }]; img.Source = b; img.Opacity = 1; } catch { }
    }

#if TESTHOOK
    (StreamItem S, string T, string I, string N)? _first; public void PlayFirst() { if (_first is { } f) Play(f.S, f.T, f.I, f.N); }
#endif
    internal async Task Detail(MetaCard card)
    {
        var ct = new CancellationTokenSource().Token; var back = Ui.Icon(Icons.ArrowL, "Back", () => _body.Content = _browse); var page = Ui.Stack(10); page.Margin = new(24, 0, 24, 30);
        var poster = new Image { Width = 170, Height = 250, Stretch = Stretch.UniformToFill }; if (card.Poster != null) _ = Pic(poster, card.Poster, 340, ct);
        var name = new TextBlock { Text = card.Name, TextWrapping = TextWrapping.Wrap }.Cls("h1").Own(); var info = Ui.Text("", "muted"); var desc = new TextBlock { TextWrapping = TextWrapping.Wrap, MaxWidth = 640, HorizontalAlignment = HorizontalAlignment.Left, LineHeight = 21, MaxLines = 8, TextTrimming = TextTrimming.WordEllipsis }.Own();
        var head = new Grid { ColumnDefinitions = new("Auto,*"), Children = { new Border { Child = poster, ClipToBounds = true, Margin = new(0, 0, 22, 0), VerticalAlignment = VerticalAlignment.Top, IsVisible = card.Poster != null }.Res(Border.CornerRadiusProperty, "TRadius"), Ui.Stack(8, name, info, desc).At(1) } };
        var below = Ui.Stack(4); page.Children.AddRange([back, head, below]); _body.Content = new ScrollViewer { Content = page };
        var m = await Stremio.Meta(_addons, card, ct); name.Text = m.Card.Name; info.Text = m.Info ?? ""; desc.Text = m.Description ?? "";
        if (m.Episodes.Count == 0 || card.Type == "movie") { ShowStreams(below, card.Type, m.Episodes.Count == 1 && card.Type != "movie" ? m.Episodes[0].Id : card.Id, m.Card.Name); return; }
        void Seasons(int s)
        {
            below.Children.Clear(); var seasons = m.Episodes.Select(e => e.Season).Distinct().ToList();
            if (seasons.Count > 1) { var c = new ComboBox { ItemsSource = seasons.Select(x => x == 0 ? "Specials" : "Season " + x).ToList(), SelectedIndex = seasons.IndexOf(s), Margin = new(0, 0, 0, 8) }; c.SelectionChanged += (_, _) => Seasons(seasons[c.SelectedIndex]); below.Children.Add(c); }
            foreach (var e in m.Episodes.Where(e => e.Season == s)) below.Children.Add(Ui.Row(e.Number > 0 ? $"{e.Number}. {e.Title}" : e.Title, false, () => { below.Children.Clear(); var b = Ui.Btn("All episodes", () => Seasons(s)); b.HorizontalAlignment = HorizontalAlignment.Left; var box = Ui.Stack(4); below.Children.Add(b); below.Children.Add(box); ShowStreams(box, card.Type, e.Id, $"{m.Card.Name} {(e.Season > 0 ? $"S{e.Season:00}E{e.Number:00}" : e.Title)}"); }));
        }
        Seasons(m.Episodes[0].Season);
    }

    void ShowStreams(StackPanel box, string type, string id, string title)
    {
        var who = _addons.Where(a => a.Has("stream", type, id)).ToList(); var st = Ui.Text("", "muted"); st.TextWrapping = TextWrapping.Wrap; box.Children.Add(Ui.Text(type == "movie" ? "Streams" : title, "h2")); box.Children.Add(st);
        if (who.Count == 0) { st.Text = "None of your addons offers streams for this. Add one that does under Manage addons."; return; }
        int left = who.Count, found = 0; st.Text = "Asking your addons";
        _ = Stremio.Streams(who, type, id, (addon, l, err) => Dispatcher.UIThread.Post(() =>
        {
            left--; found += l.Count; if (l.Count > 0 || err != null) { var h = Ui.Text(err == null ? addon : $"{addon} {err}", "muted"); h.Margin = new(12, 8, 0, 2); box.Children.Add(h); }
            foreach (var s in l)
            {
#if TESTHOOK
                if (s.Url != null) _first = (s, type, id, title);
#endif
                bool dead = s.Url == null && s.External == null; var t = new TextBlock { Text = s.Title + (dead ? "\nTorrent result, not played from addons" : s.Url == null ? "\nOpens in your browser" : ""), TextWrapping = TextWrapping.Wrap, MaxLines = 6 };
                var b = new Button { Content = t, IsEnabled = !dead }.Cls("row"); b.Click += (_, _) => { if (s.Url != null) Play(s, type, id, title); else try { Process.Start(new ProcessStartInfo(s.External!) { UseShellExecute = true }); } catch { } }; box.Children.Add(b);
            }
            st.Text = left > 0 ? "Asking your addons" : found == 0 ? "No streams found for this one." : ""; st.IsVisible = st.Text != "";
        }), CancellationToken.None);
    }

    void Play(StreamItem s, string type, string id, string title) { var m = new MediaItem { Path = s.Url!, Title = title, Headers = s.Headers, AddonId = type + "/" + id }; _w.List.Items.Add(m); _w.CloseSheet(); _w.Play(m); }

    void Manage()
    {
        var p = Ui.Stack(8); p.Margin = new(24, 4, 24, 30); p.Children.Add(Ui.Text("Your addons", "h1"));
        var intro = Ui.Text("ToastiMedia works with Stremio addons. Paste an addon's link to install it. Addons are run by other people, so only add ones you trust, and only watch what you have the right to.", "hint"); intro.MaxWidth = 620; intro.HorizontalAlignment = HorizontalAlignment.Left; p.Children.Add(intro);
        var box = new TextBox { PlaceholderText = "stremio:// or https://…/manifest.json", Width = 420 }; Button add = null!; var msg = Ui.Text("", "hint");
        async Task Install(string raw)
        {
            add.IsEnabled = false; msg.Text = "Checking the addon";
            try { var u = Stremio.Normalize(raw); if (S.Addons.Contains(u)) { msg.Text = "You already have that one."; return; } var a = await Stremio.Fetch(u); lock (Cache) Cache[u] = a; S.Addons.Add(u); _w.Save(); _w.Toast(a.Name + " added"); await Refresh(); Manage(); }
            catch (Exception e) { msg.Text = e is FormatException or ArgumentException ? e.Message : "Couldn't read an addon at that address."; }
            finally { add.IsEnabled = true; }
        }
        add = Ui.Btn("Add", () => _ = Install(box.Text ?? ""), true); box.KeyDown += (_, e) => { if (e.Key == Key.Enter) _ = Install(box.Text ?? ""); }; p.Children.Add(Ui.Line(8, box, add)); p.Children.Add(msg);
        foreach (var u in S.Addons.ToList())
        {
            Addon? a; lock (Cache) Cache.TryGetValue(u, out a);
            var t = Ui.Stack(2, new TextBlock { Text = a == null ? "Unreachable addon" : $"{a.Name} {a.Version}", FontWeight = FontWeight.SemiBold }, new TextBlock { Text = a?.Description ?? new Uri(u).Host, TextWrapping = TextWrapping.Wrap, MaxLines = 2 }.Cls("hint")); var btns = Ui.Line(6); btns.VerticalAlignment = VerticalAlignment.Center;
            if (a?.Configurable == true) btns.Children.Add(Ui.Btn("Configure", () => { try { Process.Start(new ProcessStartInfo(a.Base + "/configure") { UseShellExecute = true }); } catch { } })); btns.Children.Add(Ui.Btn("Remove", () => { S.Addons.Remove(u); _w.Save(); _ = Refresh(); Manage(); }));
            p.Children.Add(new Border { Padding = new(14, 12), Child = new Grid { ColumnDefinitions = new("*,Auto"), Children = { t, btns.At(1) } } }.Res(Border.BackgroundProperty, "TRaise").Res(Border.CornerRadiusProperty, "TRadius"));
        }
        var sug = new[] { (Cinemeta, "Cinemeta", "Stremio's own catalog of films and series: posters, descriptions and episode lists."), (OpenSubs, "OpenSubtitles", "Finds subtitles online for things you play from addons.") }.Where(x => !S.Addons.Contains(x.Item1)).ToList();
        if (sug.Count > 0) { var h = Ui.Text("Good to start with", "h2"); h.Margin = new(0, 14, 0, 0); p.Children.Add(h); }
        foreach (var (u, n, d) in sug) p.Children.Add(new Border { Padding = new(14, 12), Child = new Grid { ColumnDefinitions = new("*,Auto"), Children = { Ui.Stack(2, new TextBlock { Text = n, FontWeight = FontWeight.SemiBold }, Ui.Text(d, "hint")), Ui.Btn("Add", () => _ = Install(u)).At(1) } } }.Res(Border.BackgroundProperty, "TRaise").Res(Border.CornerRadiusProperty, "TRadius"));
        _body.Content = new ScrollViewer { Content = p };
    }
}
