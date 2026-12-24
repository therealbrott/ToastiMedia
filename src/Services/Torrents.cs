using System.Net;
using System.Text.Json;
using MonoTorrent;
using MonoTorrent.Client;

namespace ToastiMedia;

/// <summary>
/// Downloads torrents the user adds by file or magnet link, and plays video or music from them before they finish.
/// Nothing touches the network until a torrent is added or resumed, and downloaded files are never opened or run by the app.
/// </summary>
public sealed class Torrents(Settings s)
{
    public sealed class Entry { public string Source { get; set; } = ""; public List<string> Picks { get; set; } = new(); public List<string> Done { get; set; } = new(); }

    readonly Dictionary<TorrentManager, Entry> _items = new();
    readonly SemaphoreSlim _gate = new(1);
    ClientEngine? _engine; bool _loaded;
    TorrentManager? _streamOwner; LocalStream? _stream; CancellationTokenSource? _opening;
    static string Dir => Path.Combine(Settings.Dir, "torrents");
    static string ListFile => Path.Combine(Dir, "list.json");

    public IReadOnlyList<TorrentManager> Items { get { lock (_items) return _items.Keys.ToList(); } }
    public static string DefaultFolder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads", "ToastiMedia");
    string Folder => s.TorrentFolder is { Length: > 0 } f ? f : DefaultFolder;

    public static bool IsTorrent(string x) => x.StartsWith("magnet:?", StringComparison.OrdinalIgnoreCase) || x.EndsWith(".torrent", StringComparison.OrdinalIgnoreCase) && File.Exists(x);
    /// <summary>Finished files are remembered here, because the engine only knows its progress once a torrent runs. The file must still be there.</summary>
    public bool Done(TorrentManager m, ITorrentManagerFile f)
    {
        bool known; lock (_items) known = _items.TryGetValue(m, out var e) && e.Done.Contains(f.Path);
        return (known || f.Length > 0 && f.BitField.AllTrue) && new FileInfo(f.DownloadCompleteFullPath) is { Exists: true } i && i.Length == f.Length;
    }
    public static bool Wanted(ITorrentManagerFile f) => f.Priority != Priority.DoNotDownload;
    public static string Key(TorrentManager m, ITorrentManagerFile f) => "torrent:" + m.InfoHashes.V1OrV2.ToHex() + "/" + f.Path;

    EngineSettings EngineOptions()
    {
        var b = new EngineSettingsBuilder(_engine?.Settings ?? new EngineSettings())
        {
            CacheDirectory = Path.Combine(Dir, "cache"), AllowPortForwarding = s.TorrentPorts, AllowLocalPeerDiscovery = false,
            MaximumConnections = Settings.IsWeakPc ? 40 : 100, MaximumUploadRate = (int)Math.Max(1, s.TorrentUp) * 1024, MaximumDownloadRate = (int)s.TorrentDown * 1024
        };
        // Without port opening, connections are only made outwards, which works behind most routers.
        b.ListenEndPoints.Clear();
        if (s.TorrentPorts) b.ListenEndPoints["ipv4"] = new IPEndPoint(IPAddress.Any, 0);
#if TESTHOOK
        b.DhtEndPoint = null;
#endif
        return b.ToSettings();
    }

    /// <summary>Brings back earlier torrents, stopped. The user decides when they go online again.</summary>
    public async Task Load()
    {
        await _gate.WaitAsync();
        try
        {
            if (_loaded) return; _loaded = true;
            Directory.CreateDirectory(Dir); _engine = new ClientEngine(EngineOptions());
            List<Entry> l; try { l = JsonSerializer.Deserialize<List<Entry>>(File.ReadAllText(ListFile)) ?? []; } catch { l = []; }
            foreach (var e in l) try { var m = await Attach(e); if (m.HasMetadata) await ApplyPicks(m, e); } catch { }
        }
        finally { _gate.Release(); }
    }

    public async Task ApplySettings() { if (_engine != null) try { await _engine.UpdateSettingsAsync(EngineOptions()); } catch { } }

    async Task<TorrentManager> Attach(Entry e)
    {
        var o = new TorrentSettingsBuilder { MaximumConnections = Settings.IsWeakPc ? 30 : 60, UploadSlots = 4 }.ToSettings();
        Directory.CreateDirectory(Folder);
        var m = e.Source.StartsWith("magnet:", StringComparison.OrdinalIgnoreCase)
            ? await _engine!.AddStreamingAsync(MagnetLink.Parse(e.Source), Folder, o)
            : await _engine!.AddStreamingAsync(e.Source, Folder, o);
        lock (_items) _items[m] = e;
        m.TorrentStateChanged += (_, a) => { if (a.NewState == TorrentState.Seeding) _ = Finished(m); };
        return m;
    }

    static async Task ApplyPicks(TorrentManager m, Entry e) { foreach (var f in m.Files) await m.SetFilePriorityAsync(f, e.Picks.Contains(f.Path) ? Priority.Normal : Priority.DoNotDownload); }

    /// <summary>Adds a torrent without choosing any file yet. A magnet link first has to ask other people for the file list.</summary>
    public async Task<TorrentManager> Add(string source)
    {
        await Load();
        string src = source.Trim(); InfoHashes hash;
        if (src.StartsWith("magnet:", StringComparison.OrdinalIgnoreCase)) hash = MagnetLink.Parse(src).InfoHashes;
        else
        {
            // Keep a copy, so deleting the original .torrent doesn't break the download.
            var t = await Torrent.LoadAsync(src); hash = t.InfoHashes; var copy = Path.Combine(Dir, hash.V1OrV2.ToHex() + ".torrent");
            if (Path.GetFullPath(src) != Path.GetFullPath(copy)) File.Copy(src, copy, true); src = copy;
        }
        if (Items.FirstOrDefault(x => x.InfoHashes == hash) is { } had) return had;
        var e = new Entry { Source = src }; var m = await Attach(e); SaveList();
        if (!m.HasMetadata) _ = Fetch(m, e); else await ApplyPicks(m, e);
        return m;
    }

    static async Task Fetch(TorrentManager m, Entry e)
    {
        try { await m.StartAsync(); await m.WaitForMetadataAsync(); await ApplyPicks(m, e); if (e.Picks.Count == 0) await m.StopAsync(); } catch { }
    }

    public async Task Want(TorrentManager m, ITorrentManagerFile f, bool on)
    {
        Entry e; lock (_items) e = _items[m];
        if (!Safe(m, f)) return;
        if (on && !e.Picks.Contains(f.Path)) e.Picks.Add(f.Path); if (!on) e.Picks.Remove(f.Path);
        await m.SetFilePriorityAsync(f, on ? Priority.Normal : Priority.DoNotDownload); SaveList();
        if (on) await Resume(m); else if (e.Picks.Count == 0 && _streamOwner != m) await m.StopAsync();
    }

    /// <summary>A torrent names its own files, so make sure none of them can land outside the download folder.</summary>
    static bool Safe(TorrentManager m, ITorrentManagerFile f) => Path.GetFullPath(f.FullPath).StartsWith(Path.GetFullPath(m.SavePath).TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase);

    public async Task Resume(TorrentManager m)
    {
        if (m.State is TorrentState.Stopping) for (int i = 0; i < 50 && m.State == TorrentState.Stopping; i++) await Task.Delay(100);
        if (m.State is TorrentState.Stopped or TorrentState.Paused or TorrentState.Error) await m.StartAsync();
        if (!m.HasMetadata) { Entry e; lock (_items) e = _items[m]; _ = Fetch(m, e); }
    }

    public Task Pause(TorrentManager m) => m.StopAsync();

    /// <summary>Takes it off the list. Files already downloaded stay on disk.</summary>
    public async Task Remove(TorrentManager m)
    {
        if (_streamOwner == m) EndStream();
        await m.StopAsync(TimeSpan.FromSeconds(2)); await _engine!.RemoveAsync(m, RemoveMode.CacheDataOnly);
        Entry e; lock (_items) { e = _items[m]; _items.Remove(m); }
        if (e.Source.StartsWith(Dir, StringComparison.OrdinalIgnoreCase)) try { File.Delete(e.Source); } catch { }
        SaveList();
    }

    /// <summary>Finds something the player can open: the file itself once complete, otherwise a local address that fetches the needed parts first.</summary>
    public async Task<string> Open(string key)
    {
        await Load();
        var p = key["torrent:".Length..].Split('/', 2);
        var m = Items.FirstOrDefault(x => x.InfoHashes.V1OrV2.ToHex() == p[0]) ?? throw new InvalidOperationException("that torrent was removed");
        var f = m.Files.FirstOrDefault(x => x.Path == p[1]) ?? throw new InvalidOperationException("that file isn't in the torrent");
        EndStream();
        if (Done(m, f)) return f.DownloadCompleteFullPath;
        if (f.BitField.AllTrue) { await m.StopAsync(); await m.SetNeedsHashCheckAsync(); } // the finished file was moved or deleted
        var cts = _opening = new CancellationTokenSource();
        await Want(m, f, true);
        for (int i = 0; i < 600 && m.State is not (TorrentState.Downloading or TorrentState.Seeding); i++) { if (m.State == TorrentState.Error) throw new InvalidOperationException(m.Error?.Exception?.Message ?? "the torrent hit an error"); await Task.Delay(100, cts.Token); }
        await m.SetFilePriorityAsync(f, Priority.High);
        _streamOwner = m;
        var st = await m.StreamProvider!.CreateStreamAsync(f, false, cts.Token);
        if (cts.IsCancellationRequested) { st.Dispose(); throw new OperationCanceledException(); }
        _stream = new LocalStream(st, f.Length); return _stream.Url;
    }

    public void EndStream()
    {
        _opening?.Cancel(); _opening = null; try { _stream?.Dispose(); } catch { }
        _stream = null; var m = _streamOwner; _streamOwner = null;
        if (m?.State == TorrentState.Seeding) _ = Finished(m);
    }

    async Task Finished(TorrentManager m)
    {
        SaveList(); if (s.TorrentShare) return;
        try
        {
            // The player may still be reading through the torrent, so silence uploads now and stop once it lets go.
            if (_streamOwner == m) await m.UpdateSettingsAsync(new TorrentSettingsBuilder(m.Settings) { MaximumUploadRate = 1 }.ToSettings());
            else { await m.StopAsync(); if (m.Settings.MaximumUploadRate == 1) await m.UpdateSettingsAsync(new TorrentSettingsBuilder(m.Settings) { MaximumUploadRate = 0 }.ToSettings()); }
        }
        catch { }
    }

    void SaveList()
    {
        List<Entry> l;
        lock (_items) { foreach (var (m, e) in _items) if (m.HasMetadata) foreach (var f in m.Files) if (f.Length > 0 && f.BitField.AllTrue && !e.Done.Contains(f.Path)) e.Done.Add(f.Path); l = _items.Values.ToList(); }
        Settings.WriteSafe(ListFile, JsonSerializer.Serialize(l));
    }

    public void Close()
    {
        if (_engine == null) return; EndStream(); SaveList();
        try { Task.Run(async () => { await _engine.StopAllAsync(TimeSpan.FromSeconds(2)); }).Wait(3500); _engine.Dispose(); } catch { }
    }
}
