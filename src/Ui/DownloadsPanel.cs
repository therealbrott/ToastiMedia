using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using MonoTorrent;
using MonoTorrent.Client;

namespace ToastiMedia;

/// <summary>The torrents the user added, with their files.</summary>
public sealed class DownloadsPanel : UserControl
{
    readonly MainWindow _w; readonly StackPanel _list = new() { Spacing = 12 }; readonly TextBlock _msg = Ui.Text("", "hint");
    readonly List<Action> _live = new(); string _shape = "";
    const int MaxRows = 300;

    public DownloadsPanel(MainWindow w)
    {
        _w = w;
        var box = new TextBox { PlaceholderText = "Paste a magnet link", Width = 360 };
        async void Go() { var t = box.Text?.Trim() ?? ""; if (!Torrents.IsTorrent(t)) { _msg.Text = "Paste a link that starts with magnet:, or open a .torrent file."; return; } box.Text = ""; await Add(t); }
        box.KeyDown += (_, e) => { if (e.Key == Key.Enter) { Go(); e.Handled = true; } };
        var close = Ui.Icon(Icons.Close, "Close downloads", w.CloseSheet, 14); close.HorizontalAlignment = HorizontalAlignment.Right; close.VerticalAlignment = VerticalAlignment.Top; close.Margin = new(8);
        var note = Ui.Text("Play a video while it downloads. While a torrent is active, other people in it can see your internet address and get pieces from you. Only add things you have the right to share.", "hint"); note.MaxWidth = 640; note.HorizontalAlignment = HorizontalAlignment.Left;
        var page = Ui.Stack(12, Ui.Text("Downloads", "h1"), note, Ui.Line(8, box, Ui.Btn("Add", Go, true), Ui.Btn("Open .torrent file", async () => { foreach (var f in await w.Pick("Open torrent", true, [".torrent"])) await Add(f); })), _msg, _list); page.Margin = new(26, 20, 26, 30);
        Content = new Grid { Children = { new ScrollViewer { Content = page }, close } };
        var t = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) }; t.Tick += (_, _) => Update();
        AttachedToVisualTree += (_, _) => { t.Start(); Update(); }; DetachedFromVisualTree += (_, _) => t.Stop();
        _ = Start();
    }

    async Task Start() { try { await _w.Tor.Load(); } catch (Exception e) { _msg.Text = "Downloads couldn't start: " + e.Message; } Update(); }

    public async Task Add(string source)
    {
        _msg.Text = "";
        try { await _w.Tor.Add(source); } catch { _msg.Text = "That torrent couldn't be read."; }
        Update();
    }

    static string Size(double b) => b >= 1 << 30 ? $"{b / (1 << 30):0.0} GB" : b >= 1 << 20 ? $"{b / (1 << 20):0} MB" : $"{b / 1024:0} KB";

    string Status(TorrentManager m) => m.State switch
    {
        TorrentState.Metadata => $"Getting the file list from {m.OpenConnections} people",
        TorrentState.Downloading => $"{m.PartialProgress:0}%  ·  {Size(m.Monitor.DownloadRate)}/s down  ·  {Size(m.Monitor.UploadRate)}/s up  ·  {m.OpenConnections} connected",
        TorrentState.Seeding => $"Finished, sharing at {Size(m.Monitor.UploadRate)}/s",
        TorrentState.Hashing or TorrentState.FetchingHashes => "Checking files",
        TorrentState.Error => "Stopped: " + (m.Error?.Exception?.Message ?? "something went wrong"),
        TorrentState.Stopped when !m.HasMetadata => "Paused before the file list arrived",
        TorrentState.Stopped when !m.Files.Any(Torrents.Wanted) => "Choose what to play or download",
        TorrentState.Stopped when m.Files.Where(Torrents.Wanted).All(f => _w.Tor.Done(m, f)) => "Finished",
        TorrentState.Stopped or TorrentState.Paused => $"Paused at {m.PartialProgress:0}%",
        _ => "Starting"
    };

    void Update()
    {
        var l = _w.Tor.Items; var shape = string.Join("|", l.Select(m => m.InfoHashes.V1OrV2.ToHex() + m.HasMetadata));
        if (shape != _shape || _list.Children.Count == 0) { _shape = shape; _live.Clear(); _list.Children.Clear(); foreach (var m in l) _list.Children.Add(Card(m)); if (l.Count == 0) _list.Children.Add(Ui.Text("Nothing here yet. You can also drop a .torrent file on the window.", "muted")); }
        foreach (var a in _live) a();
    }

    async void Try(Func<Task> a) { try { await a(); } catch (Exception e) { _w.Toast("Couldn't do that: " + e.Message); } Update(); }

    Control Card(TorrentManager m)
    {
        var name = new TextBlock { Text = m.Name is { Length: > 0 } n ? n : "Magnet link", FontWeight = FontWeight.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis }; var st = Ui.Text("", "hint", "num");
        bool Active() => m.State is not (TorrentState.Stopped or TorrentState.Paused or TorrentState.Error or TorrentState.Stopping);
        var run = Ui.Btn("Pause", () => Try(() => Active() ? _w.Tor.Pause(m) : _w.Tor.Resume(m)));
        var bar = new ProgressBar { Height = 4, MinHeight = 4, Maximum = 100 };
        _live.Add(() => { st.Text = Status(m); bar.Value = !m.HasMetadata ? 0 : m.Files.Any(Torrents.Wanted) && m.Files.Where(Torrents.Wanted).All(f => _w.Tor.Done(m, f)) ? 100 : m.PartialProgress; run.Content = Active() ? "Pause" : "Resume"; run.IsVisible = Active() || !m.HasMetadata || m.Files.Any(f => Torrents.Wanted(f) && !_w.Tor.Done(m, f)); });
        var head = new Grid { ColumnDefinitions = new("*,Auto"), Children = { Ui.Stack(2, name, st), Ui.Line(6, run, Ui.Btn("Remove", () => Try(() => _w.Tor.Remove(m)))).At(1) } };
        var body = Ui.Stack(8, head, bar);
        if (m.HasMetadata)
        {
            var rows = Ui.Stack(2); foreach (var f in m.Files.OrderBy(f => f.Path, Media.Natural).Take(MaxRows)) rows.Children.Add(FileRow(m, f));
            if (m.Files.Count > MaxRows) rows.Children.Add(Ui.Text($"{m.Files.Count - MaxRows} more files not shown", "hint"));
            body.Children.Add(m.Files.Count > 8 ? new ScrollViewer { Content = rows, MaxHeight = 330 } : rows);
        }
        return new Border { Padding = new(14, 12), Child = body }.Res(Border.BackgroundProperty, "TRaise").Res(Border.CornerRadiusProperty, "TRadius");
    }

    Control FileRow(TorrentManager m, ITorrentManagerFile f)
    {
        var t = new TextBlock { Text = f.Path, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center }.Own(); ToolTip.SetTip(t, f.Path); var info = Ui.Text("", "hint", "num"); info.Margin = new(12, 0);
        var get = Ui.Btn("Download", () => Try(async () => { if (_w.Tor.Done(m, f)) Show(f.DownloadCompleteFullPath); else await _w.Tor.Want(m, f, !Torrents.Wanted(f)); })); get.MinWidth = 118; get.HorizontalContentAlignment = HorizontalAlignment.Center;
        var btns = Ui.Line(6); if (Media.IsMedia(f.Path)) btns.Children.Add(Ui.Btn("Play", () => _w.PlayTorrent(m, f), true)); btns.Children.Add(get);
        _live.Add(() => { bool d = _w.Tor.Done(m, f), w = Torrents.Wanted(f); info.Text = Size(f.Length) + (d ? "  done" : w ? $"  {f.BitField.PercentComplete:0}%" : ""); get.Content = d ? "Show in folder" : w ? "Cancel" : "Download"; });
        return new Grid { ColumnDefinitions = new("*,Auto,Auto"), MinHeight = 40, Children = { t, info.At(1), btns.At(2) } };
    }

    static void Show(string path) { try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe")) { ArgumentList = { "/select,", path } }); } catch { } }
}
