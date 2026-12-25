using System.Security.Cryptography;
using System.Text;
using Whisper.net;
using Whisper.net.LibraryLoader;

namespace ToastiMedia;

/// <summary>
/// Experimental offline captions. A muted second mpv decodes short audio windows as fast as it can, Whisper turns them into text,
/// and the growing .srt is reloaded in the player. Work starts at the playhead, and nothing leaves the PC.
/// </summary>
public sealed class Captions : IDisposable
{
    public sealed record Line(double Start, double End, string Text);
    public event Action<string>? FileReady;      // the .srt was created or changed
    public event Action<string>? Status;

    CancellationTokenSource? _cts;
    Task _task = Task.CompletedTask;
    readonly object _lock = new();
    static readonly SemaphoreSlim One = new(1);

    public static string ModelPath(string name)
    {
        var f = $"ggml-{name}-q5_1.bin";
        var bundled = Path.Combine(AppContext.BaseDirectory, "models", f);
        return File.Exists(bundled) ? bundled : Path.Combine(Settings.Dir, "models", f);
    }

    [System.Runtime.InteropServices.DllImport("kernel32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)] static extern nint GetModuleHandleW(string name);

    /// <summary>Whisper needs Microsoft's C++ runtime, and Windows doesn't look beside the app for it. Loading our copies first, in this order, means it is always found.</summary>
    static void LoadRuntime()
    {
        foreach (var n in new[] { "vcruntime140.dll", "vcruntime140_1.dll", "msvcp140.dll", "vcomp140.dll" })
        {
            var f = Path.Combine(AppContext.BaseDirectory, n);
            if (GetModuleHandleW(n) == 0 && File.Exists(f)) System.Runtime.InteropServices.NativeLibrary.TryLoad(f, out _);
        }
    }

    static bool NoLibrary(Exception? e) => e != null && (e is DllNotFoundException or BadImageFormatException or TypeInitializationException || e.Message.Contains("native", StringComparison.OrdinalIgnoreCase) && e.Message.Contains("librar", StringComparison.OrdinalIgnoreCase) || NoLibrary(e.InnerException));

    public bool Running => !_task.IsCompleted;

    public void Start(string media, double duration, Func<double> playhead, Settings s, string headers = "")
    {
        Stop();
        var model = ModelPath(s.CaptionModel);
        if (!File.Exists(model)) { Status?.Invoke("The caption model is missing. Download it in Settings, Advanced, Experimental."); return; }
        var cts = _cts = new();
        var (lang, tr, gpu, thr) = (s.CaptionLang, s.CaptionTranslate, s.CaptionGpu, s.CaptionThreads);
        var key = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes($"{media}|{s.CaptionModel}|{lang}|{tr}")))[..20];
        _task = Task.Run(async () =>
        {
            // Wait for the previous job to let go of the model before starting another.
            try { await One.WaitAsync(cts.Token); } catch { return; }
            try { await Work(media, duration, playhead, model, lang, tr, gpu, thr, key, headers, cts.Token); }
            catch (OperationCanceledException) { }
            catch (Exception e) { if (!cts.IsCancellationRequested) Status?.Invoke(NoLibrary(e) ? "Captions can't start because a file they need is missing. Installing ToastiMedia again fixes it" : "Captions stopped: " + e.Message); }
            finally { One.Release(); }
        });
    }

    public void Stop() { _cts?.Cancel(); _cts = null; }
    public void Dispose() => Stop();

    async Task Work(string media, double dur, Func<double> playhead, string model, string lang, bool tr, bool gpu, int threads, string key, string headers, CancellationToken ct)
    {
        var dir = Path.Combine(Settings.Dir, "captions"); Directory.CreateDirectory(dir);
        var srt = Path.Combine(dir, key + ".srt");
        if (File.Exists(srt + ".done")) { if (new FileInfo(srt) is { Exists: true, Length: > 0 }) FileReady?.Invoke(srt); else Status?.Invoke("No speech found"); return; }

        RuntimeOptions.RuntimeLibraryOrder = gpu ? [RuntimeLibrary.Vulkan, RuntimeLibrary.Cpu, RuntimeLibrary.CpuNoAvx] : [RuntimeLibrary.Cpu, RuntimeLibrary.CpuNoAvx];
        Status?.Invoke("Listening for speech"); LoadRuntime();
        using var fac = WhisperFactory.FromPath(model, new WhisperFactoryOptions { UseGpu = gpu });
        var b = fac.CreateBuilder().WithThreads(threads).WithLanguage(lang);
        if (tr) b = b.WithTranslate();
        await using var proc = b.Build();

        var lines = new List<Line>(); var done = new List<(double A, double B)>();
        const double Win = 28;
        if (dur <= 0) dur = double.MaxValue;
        while (!ct.IsCancellationRequested)
        {
            double? at = NextGap(done, Math.Max(0, playhead() - 1), dur);
            if (at == null) break;
            double a = at.Value, len = Math.Min(Win, dur - a);
            var pcm = await Task.Run(() => Decode(media, a, len + .5, headers, ct), ct);
            if (pcm.Length < 1600) { done.Add((a, a + len)); if (dur == double.MaxValue) break; continue; }
            var got = new List<Line>();
            // Whisper invents text over silence, so quiet windows are skipped outright.
            if (Rms(pcm) > 0.0015)
                await foreach (var r in proc.ProcessAsync(pcm, ct))
                {
                    var t = r.Text.Trim();
                    if (t == "" || t[0] is '[' or '(' || r.NoSpeechProbability > .8) continue;
                    got.Add(new(a + r.Start.TotalSeconds, Math.Min(a + r.End.TotalSeconds, a + len + .5), t));
                }
            double end = a + len;
            // The last line may be cut mid-word by the window edge: redo it at the start of the next window.
            if (got.Count > 1 && end < dur - 1 && got[^1].Start > a + 8 && got[^1].End > end - 1.5) { end = got[^1].Start; got.RemoveAt(got.Count - 1); }
            lines.RemoveAll(l => l.Start >= a - .05 && l.Start < end);
            lines.AddRange(got); done.Add((a, end));
            ct.ThrowIfCancellationRequested();
            Settings.WriteSafe(srt, ToSrt(lines));
            if (lines.Count > 0) FileReady?.Invoke(srt);
        }
        if (!ct.IsCancellationRequested && dur != double.MaxValue) { Settings.WriteSafe(srt + ".done", ""); Status?.Invoke(lines.Count > 0 ? "Captions finished" : "No speech found"); }
    }

    /// <summary>First uncaptioned moment at or after the playhead, then whatever was skipped before it.</summary>
    public static double? NextGap(List<(double A, double B)> done, double from, double dur)
    {
        double? Find(double t)
        {
            bool moved = true;
            while (moved) { moved = false; foreach (var (a, b) in done) if (t >= a - .01 && t < b - .01) { t = b; moved = true; } }
            return t < dur - .3 ? t : null;
        }
        return Find(from) ?? Find(0);
    }

    static float Rms(float[] p) { double s = 0; foreach (var x in p) s += x * x; return (float)Math.Sqrt(s / p.Length); }

    static float[] Decode(string media, double start, double len, string headers, CancellationToken ct)
    {
        var tmp = Path.Combine(Path.GetTempPath(), "toasti-" + Guid.NewGuid().ToString("N") + ".pcm");
        try
        {
            using var end = new ManualResetEventSlim();
            using (var m = new Mpv([("config", "no"), ("load-scripts", "no"), ("ytdl", "no"), ("vid", "no"), ("sid", "no"), ("vo", "null"), ("ao", "pcm"), ("ao-pcm-file", tmp), ("ao-pcm-waveheader", "no"),
                ("audio-samplerate", "16000"), ("audio-channels", "mono"), ("audio-format", "s16"), ("start", start.ToString("0.###")), ("length", len.ToString("0.###")), ("hr-seek", "yes"), ("idle", "yes"), ("demuxer-max-bytes", "16MiB"), ("http-header-fields", headers)]))
            {
                m.EndFile += (_, _) => end.Set();
                m.Start(); m.Cmd("loadfile", media);
                end.Wait(TimeSpan.FromSeconds(60), ct);
            }
            if (!File.Exists(tmp)) return [];
            var b = File.ReadAllBytes(tmp); var f = new float[b.Length / 2];
            for (int i = 0; i < f.Length; i++) f[i] = BitConverter.ToInt16(b, i * 2) / 32768f;
            return f;
        }
        finally { try { File.Delete(tmp); } catch { } }
    }

    public static string ToSrt(List<Line> lines)
    {
        static string T(double s) { var t = TimeSpan.FromSeconds(Math.Max(0, s)); return $"{(int)t.TotalHours:00}:{t.Minutes:00}:{t.Seconds:00},{t.Milliseconds:000}"; }
        var sb = new StringBuilder(); int i = 1;
        foreach (var l in lines.OrderBy(x => x.Start)) sb.Append(i++).Append('\n').Append(T(l.Start)).Append(" --> ").Append(T(l.End)).Append('\n').Append(l.Text).Append("\n\n");
        return sb.ToString();
    }
}
