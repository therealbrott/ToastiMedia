using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;
using System.Xml.Linq;

namespace ToastiMedia;

public sealed class MediaItem : INotifyPropertyChanged
{
    public required string Path { get; init; }
    public required string Title { get; init; }
    /// <summary>HTTP headers an addon asked for.</summary>
    public Dictionary<string, string>? Headers { get; init; }
    /// <summary>Addon lookup key ("movie/tt123") used to find matching online subtitles.</summary>
    public string? AddonId { get; init; }
    /// <summary>Playing from a torrent. The real address is worked out at play time, because it changes.</summary>
    public bool IsTorrent => Path.StartsWith("torrent:", StringComparison.Ordinal);
    public string? Source { get; set; }
    /// <summary>A page for the mini browser.</summary>
    public bool IsWeb => Path.StartsWith("web:https://", StringComparison.Ordinal);
    /// <summary>Addon links can carry the user's account key, so they are never written to history, the saved queue or shared playlists.</summary>
    public bool Private => AddonId != null || Headers != null;
    public bool IsLocal => !IsUrl && !IsTorrent && !IsWeb;
    public bool IsUrl => Media.IsUrl(Path);
    public string Folder => IsTorrent ? "Downloads" : IsWeb ? new Uri(Path[4..]).Host.Replace("www.", "") : IsUrl ? new Uri(Path).Host : System.IO.Path.GetFileName(System.IO.Path.GetDirectoryName(Path) ?? "") ?? "";
    bool _playing;
    public bool Playing { get => _playing; set { _playing = value; PropertyChanged?.Invoke(this, new(nameof(Playing))); } }
    public event PropertyChangedEventHandler? PropertyChanged;
}

public static partial class Media
{
    static HashSet<string> Set(string s) => s.Split(' ').Select(x => "." + x).ToHashSet(StringComparer.OrdinalIgnoreCase);
    public static readonly HashSet<string> Video = Set("mp4 mkv webm mov avi wmv flv m4v mpg mpeg mpe m2v ts mts m2ts m2t 3gp 3g2 ogv ogm vob divx xvid rm rmvb asf f4v mxf gif apng y4m ivf h264 264 h265 265 hevc av1 obu dv nut wtv dvr-ms amv nsv bik smk mjpeg mjpg vp9 vp8 tod mod trp evo");
    public static readonly HashSet<string> Audio = Set("mp3 flac wav m4a aac ogg oga opus wma aiff aif alac ape wv mka ac3 eac3 dts amr au caf tta mpc spx dsf dff m4b mp2 weba tak shn");
    public static readonly HashSet<string> Subs = Set("srt ass ssa vtt sub idx sup lrc smi ttml scc mks");
    public static readonly HashSet<string> Lists = Set("m3u m3u8 pls xspf");

    static string Ext(string p) => System.IO.Path.GetExtension(p);
    public static bool IsMedia(string p) => Video.Contains(Ext(p)) || Audio.Contains(Ext(p));
    public static bool IsSub(string p) => Subs.Contains(Ext(p));
    public static bool IsList(string p) => Lists.Contains(Ext(p)) && !IsUrl(p);

    /// <summary>Only these schemes reach mpv. Its internal ones (edl://, memory://, lavf://…) could read local files from a hostile playlist.</summary>
    public static bool IsUrl(string p) => Uri.TryCreate(p, UriKind.Absolute, out var u) && u.Scheme is "http" or "https" or "rtsp" or "rtmp" or "rtmps" or "rtsps" or "mms" or "srt" or "udp" or "rtp";

    [LibraryImport("shlwapi.dll", StringMarshalling = StringMarshalling.Utf16)] private static partial int StrCmpLogicalW(string a, string b);
    public static readonly Comparer<string> Natural = Comparer<string>.Create(StrCmpLogicalW);

    public static MediaItem Item(string path, string? title = null) => new()
    {
        Path = path,
        Title = !string.IsNullOrWhiteSpace(title) ? title : IsUrl(path) ? Uri.UnescapeDataString(new Uri(path).AbsolutePath.Split('/').LastOrDefault(x => x != "") ?? new Uri(path).Host) : System.IO.Path.GetFileNameWithoutExtension(path)
    };

    /// <summary>Turns any mix of files, folders, playlists and links into playable items.</summary>
    public static List<MediaItem> Expand(IEnumerable<string> inputs)
    {
        var o = new List<MediaItem>();
        foreach (var raw in inputs)
        {
            var p = raw.Trim().Trim('"');
            try
            {
                if (IsUrl(p)) o.Add(Item(p));
                else if (Directory.Exists(p))
                    o.AddRange(Directory.EnumerateFiles(p, "*", new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true, MaxRecursionDepth = 8 })
                        .Where(IsMedia).Order(Natural).Take(20000).Select(f => Item(f)));
                else if (File.Exists(p)) { if (IsList(p)) o.AddRange(ReadList(p)); else if (!IsSub(p)) o.Add(Item(System.IO.Path.GetFullPath(p))); }
            }
            catch { }
        }
        return o;
    }

    public static List<MediaItem> ReadList(string file)
    {
        var o = new List<MediaItem>();
        var dir = System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(file))!;
        void Add(string? loc, string? title)
        {
            if (string.IsNullOrWhiteSpace(loc)) return;
            loc = loc.Trim();
            if (loc.StartsWith("file:", StringComparison.OrdinalIgnoreCase) && Uri.TryCreate(loc, UriKind.Absolute, out var u)) loc = u.LocalPath;
            if (!IsUrl(loc))
            {
                if (loc.Contains("://")) return;
                loc = System.IO.Path.GetFullPath(loc, dir);
                // Just looking at a file on another computer makes Windows offer it the user's sign-in, so a playlist may only name network files on the share it came from itself.
                if (loc.StartsWith(@"\\") && !string.Equals(System.IO.Path.GetPathRoot(loc), System.IO.Path.GetPathRoot(dir), StringComparison.OrdinalIgnoreCase)) return;
            }
            o.Add(Item(loc, title));
        }
        if (Ext(file).Equals(".xspf", StringComparison.OrdinalIgnoreCase))
        {
            foreach (var t in XDocument.Load(file).Descendants().Where(x => x.Name.LocalName == "track"))
            {
                string? V(string n) => t.Elements().FirstOrDefault(x => x.Name.LocalName == n)?.Value;
                var loc = V("location")?.Trim();
                if (loc != null && !loc.Contains("://") ) loc = Uri.UnescapeDataString(loc);
                Add(loc, V("title"));
            }
            return o;
        }
        var lines = File.ReadAllLines(file);
        if (Ext(file).Equals(".pls", StringComparison.OrdinalIgnoreCase))
        {
            var kv = lines.Select(l => l.Split('=', 2)).Where(a => a.Length == 2).GroupBy(a => a[0].Trim().ToLowerInvariant()).ToDictionary(g => g.Key, g => g.First()[1]);
            foreach (var k in kv.Keys.Where(k => k.StartsWith("file")).OrderBy(k => int.TryParse(k[4..], out var n) ? n : 0)) Add(kv[k], kv.GetValueOrDefault("title" + k[4..]));
            return o;
        }
        string? next = null;
        foreach (var l in lines.Select(x => x.Trim('\uFEFF', ' ', '\t')))
        {
            // An HLS manifest is one stream, not a list of videos.
            if (l.StartsWith("#EXT-X-")) return lines.Any(x => x.Contains(@"\\") || x.Contains("//") && !x.Contains("http://", StringComparison.OrdinalIgnoreCase) && !x.Contains("https://", StringComparison.OrdinalIgnoreCase) || x.Contains("file:", StringComparison.OrdinalIgnoreCase)) ? [] : [Item(System.IO.Path.GetFullPath(file))];
            if (l.StartsWith("#EXTINF", StringComparison.OrdinalIgnoreCase)) { int c = l.LastIndexOf(','); next = c > 0 ? l[(c + 1)..] : null; }
            else if (l != "" && l[0] != '#') { Add(l, next); next = null; }
        }
        return o;
    }

    public static void WriteList(string file, IEnumerable<MediaItem> items)
    {
        if (Ext(file).Equals(".xspf", StringComparison.OrdinalIgnoreCase))
        {
            XNamespace n = "http://xspf.org/ns/0/";
            new XDocument(new XElement(n + "playlist", new XAttribute("version", 1), new XElement(n + "trackList",
                items.Where(i => !i.IsTorrent && !i.IsWeb && !i.Private).Select(i => new XElement(n + "track", new XElement(n + "location", new Uri(i.Path).AbsoluteUri), new XElement(n + "title", i.Title)))))).Save(file);
            return;
        }
        var sb = new StringBuilder("#EXTM3U\n");
        foreach (var i in items.Where(i => !i.IsTorrent && !i.IsWeb && !i.Private)) sb.Append("#EXTINF:-1,").Append(i.Title.ReplaceLineEndings(" ")).Append('\n').Append(i.Path).Append('\n');
        File.WriteAllText(file, sb.ToString(), new UTF8Encoding(false));
    }
}

public sealed class Playlist
{
    public ObservableCollection<MediaItem> Items { get; } = new();
    public MediaItem? Current { get; private set; }
    public int Index => Current == null ? -1 : Items.IndexOf(Current);
    readonly Stack<MediaItem> _back = new();
    readonly HashSet<MediaItem> _played = new();

    public void Select(MediaItem? m, bool remember = true)
    {
        if (Current != null) { Current.Playing = false; if (remember && m != Current) _back.Push(Current); }
        Current = m;
        if (m != null) { m.Playing = true; _played.Add(m); }
    }

    public MediaItem? Next(bool shuffle, string loop, bool auto)
    {
        if (Items.Count == 0) return null;
        if (auto && loop == "one") return Current;
        if (shuffle)
        {
            var left = Items.Where(x => !_played.Contains(x)).ToList();
            if (left.Count == 0) { if (loop != "all") return null; _played.Clear(); left = Items.Where(x => x != Current || Items.Count == 1).ToList(); }
            return left[Random.Shared.Next(left.Count)];
        }
        int i = Index + 1;
        return i < Items.Count ? Items[i] : loop == "all" ? Items[0] : null;
    }

    public MediaItem? Previous(bool shuffle)
    {
        if (shuffle) while (_back.Count > 0) { var b = _back.Pop(); if (Items.Contains(b)) return b; }
        int i = Index - 1;
        return i >= 0 && i < Items.Count ? Items[i] : null;
    }

    public void Clear() { Items.Clear(); _back.Clear(); _played.Clear(); Current = null; }
}
