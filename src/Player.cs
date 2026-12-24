using System.Collections.Concurrent;
using System.Globalization;
using System.Text.Json;

namespace ToastiMedia;

public sealed record Track(int Id, string Type, string Label, bool Selected, bool External, bool Image, string? File);
public sealed record Chapter(string Title, double Time);

/// <summary>Playback on top of <see cref="Mpv"/>: maps Settings to engine options and keeps a cheap snapshot of state for the UI.</summary>
public sealed class Player : IDisposable
{
    public readonly Mpv Mpv;
    readonly ConcurrentDictionary<string, string?> _p = new();
    readonly Dictionary<string, string> _applied = new();

    public event Action<string>? Changed;   // raised off the UI thread
    public event Action? Loaded;
    public event Action<EndReason, string?>? Ended;

    static readonly string[] Watched = ["time-pos", "duration", "pause", "mute", "speed", "track-list", "chapter-list",
        "paused-for-cache", "demuxer-cache-time", "eof-reached", "idle-active", "hwdec-current", "video-format", "ab-loop-a", "ab-loop-b", "dwidth",
        "metadata/by-key/title", "metadata/by-key/artist", "metadata/by-key/album_artist", "metadata/by-key/album", "metadata/by-key/icy-title"];

    public Player(Settings s, string? log = null)
    {
        Mpv = new Mpv([("vo", "libmpv"), ("config", "no"), ("load-scripts", "no"), ("ytdl", "no"), ("osc", "no"), ("osd-level", "0"),
            ("input-default-bindings", "no"), ("input-vo-keyboard", "no"), ("idle", "yes"), ("keep-open", "no"),
            ("hwdec", s.Hwdec == "auto" ? "auto-safe" : s.Hwdec), ("audio-display", "embedded-first"), ("cache", "auto"),
            ("demuxer-max-bytes", Settings.IsWeakPc ? "48MiB" : "128MiB"), ("demuxer-max-back-bytes", Settings.IsWeakPc ? "16MiB" : "48MiB"),
            ("audio-client-name", "ToastiMedia"), ("user-agent", "ToastiMedia"), ("sub-fix-timing", "yes"), ("image-display-duration", "inf")], log);
        Mpv.PropertyChanged += (n, v) => { _p[n] = v; if (n is not ("time-pos" or "demuxer-cache-time")) Changed?.Invoke(n); };
        Mpv.FileLoaded += () => Loaded?.Invoke();
        Mpv.EndFile += (r, e) => Ended?.Invoke(r, e);
        foreach (var w in Watched) Mpv.Observe(w);
        Apply(s);
        Mpv.Start();
    }

    double D(string n) => double.TryParse(_p.GetValueOrDefault(n), NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : 0;
    bool B(string n) => _p.GetValueOrDefault(n) == "yes";

    public double Time => D("time-pos");
    public double Duration => D("duration");
    public double CacheTime => D("demuxer-cache-time");
    public bool Paused => B("pause");
    public bool Idle => _p.GetValueOrDefault("idle-active") != "no";
    public bool Buffering => B("paused-for-cache");
    public double Speed => D("speed") is var v && v > 0 ? v : 1;
    public string Tag(string name) => _p.GetValueOrDefault("metadata/by-key/" + name) ?? "";
    public bool HasVideo => _p.GetValueOrDefault("video-format") is { Length: > 0 };
    public string? Hwdec => _p.GetValueOrDefault("hwdec-current");
    public double LoopA => _p.GetValueOrDefault("ab-loop-a") is null or "no" ? -1 : D("ab-loop-a");
    public double LoopB => _p.GetValueOrDefault("ab-loop-b") is null or "no" ? -1 : D("ab-loop-b");

    public List<Track> Tracks()
    {
        var o = new List<Track>();
        try
        {
            using var d = JsonDocument.Parse(_p.GetValueOrDefault("track-list") ?? "[]");
            foreach (var t in d.RootElement.EnumerateArray())
            {
                string? S(string k) => t.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
                bool F(string k) => t.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.True;
                int id = t.GetProperty("id").GetInt32();
                string? file = S("external-filename");
                var parts = new[] { S("title") ?? (file != null ? Path.GetFileName(file) : null), S("lang")?.ToUpperInvariant(), S("codec") }.Where(x => !string.IsNullOrEmpty(x)).Distinct();
                o.Add(new(id, S("type") ?? "", string.Join(", ", parts) is { Length: > 0 } l ? l : "Track " + id, F("selected"), F("external"), F("albumart") || F("image"), file));
            }
        }
        catch { }
        return o;
    }

    public List<Chapter> Chapters()
    {
        try
        {
            using var d = JsonDocument.Parse(_p.GetValueOrDefault("chapter-list") ?? "[]");
            return d.RootElement.EnumerateArray().Select((c, i) => new Chapter(
                c.TryGetProperty("title", out var t) && t.GetString() is { Length: > 0 } s ? s : "Chapter " + (i + 1), c.GetProperty("time").GetDouble())).ToList();
        }
        catch { return []; }
    }

    static string N(double v) => v.ToString("0.####", CultureInfo.InvariantCulture);
    void P(string k, string v) { if (_applied.GetValueOrDefault(k) != v) { _applied[k] = v; Mpv.Set(k, v); } }

    /// <summary>Pushes settings to the engine. Values already applied are skipped, so calling this per slider tick is cheap.</summary>
    public void Apply(Settings s)
    {
        string q = s.Quality == "auto" ? (Settings.IsWeakPc ? "potato" : "balanced") : s.Quality;
        bool low = q == "potato", high = q == "high";
        P("hwdec", s.Hwdec == "auto" ? "auto-safe" : s.Hwdec);
        P("scale", low ? "bilinear" : high ? "ewa_lanczossharp" : "spline36");
        P("cscale", low ? "bilinear" : high ? "spline36" : "bilinear");
        P("dscale", low ? "bilinear" : "mitchell");
        P("dither-depth", low ? "no" : "auto");
        P("correct-downscaling", low ? "no" : "yes");
        P("linear-downscaling", high ? "yes" : "no");
        P("sigmoid-upscaling", high ? "yes" : "no");
        P("hdr-compute-peak", low ? "no" : "auto");
        P("vd-lavc-skiploopfilter", low ? "nonref" : "default");
        P("deband", s.Deband ? "yes" : "no");
        P("video-sync", s.Interpolation ? "display-resample" : "audio");
        P("interpolation", s.Interpolation ? "yes" : "no");
        P("tone-mapping", s.ToneMap);
        P("deinterlace", s.Deinterlace);
        P("video-aspect-override", s.Aspect == "auto" ? "no" : s.Aspect);
        P("keepaspect", s.Fit == "stretch" ? "no" : "yes");
        P("panscan", s.Fit == "crop" ? "1" : "0");
        P("video-rotate", s.Rotate.ToString());
        P("video-zoom", N(s.Zoom));
        P("brightness", N(s.Brightness)); P("contrast", N(s.Contrast)); P("saturation", N(s.Saturation)); P("gamma", N(s.Gamma)); P("hue", N(s.Hue));
        P("screenshot-format", s.ShotFormat);
        P("screenshot-dir", s.ShotFolder is { Length: > 0 } f ? f : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "ToastiMedia"));
        P("screenshot-template", "%F %P");

        P("volume-max", N(Math.Max(100, s.VolumeMax)));
        P("volume", N(Math.Min(s.Volume, s.VolumeMax)));
        P("mute", s.Mute ? "yes" : "no");
        P("audio-device", s.AudioDevice);
        P("audio-channels", s.Channels);
        P("audio-delay", N(s.AudioDelay));
        P("alang", s.AudioLang);
        P("audio-pitch-correction", s.PitchCorrection ? "yes" : "no");
        P("hr-seek", s.PreciseSeek ? "yes" : "default");
        P("stop-screensaver", s.KeepAwake ? "yes" : "no");
        P("af", Filters(s));

        P("sub-visibility", s.SubsOn ? "yes" : "no");
        P("sub-auto", s.SubAutoLoad ? "fuzzy" : "no");
        P("slang", s.SubLang);
        P("sub-font", s.SubFont);
        P("sub-font-size", N(s.SubSize));
        P("sub-color", s.SubColor);
        P("sub-outline-color", s.SubOutline);
        P("sub-outline-size", N(s.SubOutlineSize));
        P("sub-shadow-offset", N(s.SubShadow));
        P("sub-bold", s.SubBold ? "yes" : "no");
        P("sub-border-style", s.SubBox > 0 ? "background-box" : "outline-and-shadow");
        P("sub-back-color", $"#{(int)(s.SubBox * 255):X2}000000");
        P("sub-delay", N(s.SubDelay));
        P("sub-ass-override", s.SubOverride ? "force" : "scale");
        P("lavfi-complex", "");
    }

    public void SetSubPos(double v) => P("sub-pos", N(Math.Clamp(v, 0, 150)));

    public static readonly int[] EqBands = [31, 62, 125, 250, 500, 1000, 2000, 4000, 8000, 16000];

    static string Filters(Settings s)
    {
        var f = new List<string>();
        if (s.EqOn)
        {
            var on = EqBands.Select((hz, i) => (hz, g: s.Eq[i])).Where(x => Math.Abs(x.g) > .05).Select(x => $"equalizer=f={x.hz}:t=o:w=1:g={N(x.g)}").ToList();
            if (on.Count > 0) f.Add("lavfi=[" + string.Join(",", on) + "]");
        }
        if (s.Normalize) f.Add("lavfi=[dynaudnorm=f=250:g=15:p=0.9]");
        return string.Join(",", f);
    }

    /// <summary>Draws a visualiser for music that has no video track. Reset before every load.</summary>
    public void Visualize(string kind)
    {
        string g = kind switch
        {
            "spectrum" => "showcqt=s=1280x720:fps=30:axis=0:count=2",
            "wave" => "showwaves=s=1280x720:rate=30:mode=cline:colors=" + Themes.Current.Accent.Replace("#", "0x"),
            _ => ""
        };
        P("lavfi-complex", g == "" ? "" : $"[aid1]asplit[ao][v];[v]{g}[vo]");
    }

    /// <summary>mpv's comma-separated header format. Line breaks are refused so an addon cannot smuggle in extra headers.</summary>
    public static string HeaderList(MediaItem m) => m.Headers == null ? "" : string.Join(",", m.Headers.Where(h => !(h.Key + h.Value).AsSpan().ContainsAny('\r', '\n')).Select(h => (h.Key + ": " + h.Value).Replace("\\", "\\\\").Replace(",", "\\,")));

    public void Load(MediaItem m, double start)
    {
        P("lavfi-complex", "");
        Mpv.Set("http-header-fields", HeaderList(m));
        Mpv.Set("start", start > 0 ? N(start) : "none");
        Mpv.Set("force-media-title", m.Title);
        Mpv.Set("sid", "auto"); Mpv.Set("aid", "auto");
        Mpv.Cmd("loadfile", m.Source ?? m.Path);
        Mpv.Set("pause", false);
    }

    public void Seek(double t, bool precise = false) => Mpv.Cmd("seek", N(Math.Max(0, t)), precise ? "absolute+exact" : "absolute");
    public void SeekBy(double d) => Mpv.Cmd("seek", N(d), "relative");
    public void Pause(bool v) => Mpv.Set("pause", v);
    public void Stop() => Mpv.Cmd("stop");
    public void AddSub(string f, string title = "") => Mpv.Cmd("sub-add", f, "select", title);

    public List<(string Id, string Name)> AudioDevices()
    {
        try
        {
            using var d = JsonDocument.Parse(Mpv.Get("audio-device-list") ?? "[]");
            return d.RootElement.EnumerateArray().Select(x => (x.GetProperty("name").GetString()!, x.GetProperty("description").GetString()!)).ToList();
        }
        catch { return [("auto", "Default")]; }
    }

    public void Dispose() => Mpv.Dispose();
}
