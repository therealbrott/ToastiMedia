using System.Diagnostics;
using System.IO.Compression;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text.Json;

namespace ToastiMedia;

/// <summary>Keeps the app current from its GitHub releases. Fetches only files that changed, checks each one, and swaps them in the next time the app starts. See docs/UPDATES.md.</summary>
public static class Updater
{
    public const string Page = "https://github.com/therealbrott/ToastiMedia/releases/latest";
    const string Zip = "ToastiMedia-win-x64.zip", List = "files.json", Inner = "ToastiMedia/";
#if TESTHOOK
    static readonly string Api = Environment.GetEnvironmentVariable("TOASTIMEDIA_API") ?? "http://127.0.0.1:1"; const string Files = "http://127.0.0.1:8399/";
#else
    const string Api = "https://api.github.com/repos/therealbrott/ToastiMedia/releases", Files = "https://github.com/therealbrott/ToastiMedia/releases/download/";
#endif

    public enum State { Idle, Checking, UpToDate, Available, Downloading, Ready, Failed }
    public static State Now { get; private set; }
    public static string Detail { get; private set; } = "";
    public static string Notes { get; private set; } = "";
    public static Version? Latest { get; private set; }
    public static int Percent { get; private set; }
    /// <summary>Raised on a background thread.</summary>
    public static event Action? Changed;

    public sealed record Entry(string path, long size, string sha256);
    public sealed record Staged(string version, List<Entry> files, bool back = false);
    public sealed record Past(Version Version, DateTime Date);
    sealed record Release(Version Version, string ZipUrl, string ListUrl, string ListDigest);

    static readonly string App = Path.GetFullPath(AppContext.BaseDirectory), Work = Path.Combine(App, "update"), New = Path.Combine(Work, "new"), Old = Path.Combine(Work, "old");
    static readonly string Marker = Path.Combine(Work, "ready.json"), Journal = Path.Combine(Work, "swapping"), Repair = Path.Combine(App, "Repair ToastiMedia.cmd"), FailNote = Path.Combine(Settings.Dir, "update-failed.txt");
    static readonly SemaphoreSlim Gate = new(1);
    static Release? _release;

    public static Version Current { get { var v = typeof(Updater).Assembly.GetName().Version!; return new(v.Major, v.Minor, v.Build); } }

#if TESTHOOK
    public static void Fake(State s, string v, string detail = "", int pct = 0) { Latest = Version.Parse(v); Set(s, detail, pct); }
#endif
    static void Set(State s, string detail = "", int percent = 0) { (Now, Detail, Percent) = (s, detail, percent); Changed?.Invoke(); }

    static HttpClient Client()
    {
        var h = new HttpClient(new SocketsHttpHandler { AutomaticDecompression = DecompressionMethods.None, ConnectTimeout = TimeSpan.FromSeconds(15) }) { Timeout = TimeSpan.FromSeconds(90) };
        h.DefaultRequestHeaders.UserAgent.ParseAdd("ToastiMedia"); return h;
    }

    /// <summary>Looks for a newer release, and gets it ready when asked to. Never throws.</summary>
    /// <param name="asked">The user pressed the button, so try again even if this version failed before.</param>
    public static async Task Check(bool download, bool asked = false)
    {
        if (!await Gate.WaitAsync(0)) return;
        try
        {
            if (Now == State.Ready) return;
            using var http = Client();
            Set(State.Checking); _release = await Find(http);
            if (_release == null) { Set(State.UpToDate); return; }
            Latest = _release.Version;
            if (!CanWrite()) { Set(State.Available, "ToastiMedia's folder is read-only, so download this one from its page."); return; }
            if (File.Exists(FailNote) && !asked) { Set(State.Available, File.ReadAllText(FailNote)); return; }
            if (!download) { Set(State.Available); return; }
            // Another ToastiMedia from this folder may be fetching the same thing.
            FileStream hold; try { hold = new FileStream(Path.Combine(Work, "busy"), FileMode.Create, FileAccess.Write, FileShare.None, 1, FileOptions.DeleteOnClose); } catch (IOException) { Set(State.Idle); return; }
            using (hold)
            {
                if (Read() is { } had && had.version == _release.Version.ToString()) { Set(State.Ready); return; }
                Set(State.Downloading); await Fetch(http, _release); try { File.Delete(FailNote); } catch { } Set(State.Ready);
            }
        }
        catch (Exception e)
        {
            Set(State.Failed, Why(e));
        }
        finally { Gate.Release(); }
    }

    static async Task<Release?> Find(HttpClient http)
    {
        using var d = JsonDocument.Parse(await http.GetStringAsync(Api + "/latest")); var r = d.RootElement;
        if (Number(r) is not { } n || n <= Current) return null;
        Notes = r.TryGetProperty("body", out var b) ? b.GetString() ?? "" : "";
        return Parse(r, n);
    }

    static Version? Number(JsonElement r) => Version.TryParse(r.GetProperty("tag_name").GetString()?.TrimStart('v'), out var v) && v.Build >= 0 ? new(v.Major, v.Minor, v.Build) : null;
    static bool Published(JsonElement r) => !(r.TryGetProperty("draft", out var d) && d.GetBoolean()) && !(r.TryGetProperty("prerelease", out var p) && p.GetBoolean());

    static Release Parse(JsonElement r, Version n)
    {
        JsonElement Asset(string name) => r.GetProperty("assets").EnumerateArray().FirstOrDefault(a => a.GetProperty("name").GetString() == name) is { ValueKind: JsonValueKind.Object } a ? a : throw new InvalidDataException("This release can't be installed from inside the app. Download it from its page.");
        // Only files attached to this app's own releases, wherever the answer came from.
        static string Url(JsonElement a) => a.GetProperty("browser_download_url").GetString() is { } u && u.StartsWith(Files, StringComparison.Ordinal) ? u : throw new InvalidDataException("This release points somewhere other than ToastiMedia's page.");
        var list = Asset(List);
        return new(n, Url(Asset(Zip)), Url(list), list.GetProperty("digest").GetString() is { } g && g.StartsWith("sha256:") ? g[7..] : throw new InvalidDataException("GitHub gave no checksum for this release."));
    }

    /// <summary>Older versions that are really published and can be checked file by file. 1.0.0 has no file list, so it never appears.</summary>
    public static async Task<List<Past>> Older()
    {
        using var http = Client(); using var d = JsonDocument.Parse(await http.GetStringAsync(Api + "?per_page=50")); var o = new List<Past>();
        foreach (var r in d.RootElement.EnumerateArray())
            if (Published(r) && Number(r) is { } n && n < Current) try { Parse(r, n); o.Add(new(n, r.GetProperty("published_at").GetDateTime())); } catch (Exception e) when (e is InvalidDataException or KeyNotFoundException or InvalidOperationException) { }
        return o.OrderByDescending(x => x.Version).ToList();
    }

    /// <summary>Gets an older version ready. It is looked up on GitHub again now, so one that was withdrawn is refused, and it passes the same checks as an update.</summary>
    public static async Task<bool> GoBack(Version to)
    {
        if (to >= Current || !await Gate.WaitAsync(0)) return false;
        try
        {
            if (!CanWrite()) { Set(State.Failed, "ToastiMedia's folder is read-only."); return false; }
            FileStream hold; try { hold = new FileStream(Path.Combine(Work, "busy"), FileMode.Create, FileAccess.Write, FileShare.None, 1, FileOptions.DeleteOnClose); } catch (IOException) { return false; }
            using (hold) using (var http = Client())
            {
                Latest = to; Notes = ""; Set(State.Downloading); using var d = JsonDocument.Parse(await http.GetStringAsync($"{Api}/tags/v{to}"));
                if (!Published(d.RootElement) || Number(d.RootElement) != to) throw new InvalidDataException("That version isn't published.");
                await Fetch(http, Parse(d.RootElement, to), true); Set(State.Ready); return true;
            }
        }
        catch (Exception e) { Set(State.Failed, Why(e)); return false; }
        finally { Gate.Release(); }
    }

    static string Why(Exception e) => e switch { HttpRequestException { StatusCode: HttpStatusCode.NotFound } => "That version isn't on GitHub.", HttpRequestException { StatusCode: HttpStatusCode.Forbidden or HttpStatusCode.TooManyRequests } => "GitHub is busy. Try again later.",
        HttpRequestException or TaskCanceledException => "Couldn't reach GitHub.", IOException x when (x.HResult & 0xFFFF) is 112 or 39 => "There isn't enough free disk space.", _ => e.Message };

    /// <summary>Downloads what differs from the running copy into update\new, then marks it ready to install.</summary>
    static async Task Fetch(HttpClient http, Release r, bool back = false)
    {
        var raw = await http.GetByteArrayAsync(r.ListUrl);
        if (!Convert.ToHexString(SHA256.HashData(raw)).Equals(r.ListDigest, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("The update's file list didn't match its checksum.");
        var all = JsonSerializer.Deserialize<List<Entry>>(raw) ?? []; if (!all.Any(e => e.path == "ToastiMedia.exe")) throw new InvalidDataException("The update's file list is incomplete.");
        var want = await Task.Run(() => all.Where(e => !Same(Target(App, e.path), e)).ToList());
        if (want.Count == 0) throw new InvalidDataException("This release is the same as the copy you have.");
        try { File.Delete(Marker); } catch { } Wipe(New); Directory.CreateDirectory(New);
        long total = Math.Max(1, want.Sum(e => e.size)), done = 0; int last = -1;
        await Task.Run(() =>
        {
            using var remote = new RangeStream(http, r.ZipUrl); using var zip = new ZipArchive(remote, ZipArchiveMode.Read);
            var names = zip.Entries.ToDictionary(e => e.FullName.Replace('\\', '/'), StringComparer.Ordinal); var buf = new byte[1 << 17];
            foreach (var e in want)
            {
                if (!names.TryGetValue(Inner + e.path, out var z) || z.Length != e.size) throw new InvalidDataException("The update is missing " + e.path + ".");
                var to = Target(New, e.path); Directory.CreateDirectory(Path.GetDirectoryName(to)!);
                using (var i = z.Open()) using (var o = File.Create(to))
                {
                    long left = e.size; int n;
                    while ((n = i.Read(buf)) > 0) { if ((left -= n) < 0) throw new InvalidDataException(e.path + " is bigger than expected."); o.Write(buf, 0, n); done += n; int p = (int)(done * 100 / total); if (p != last) Set(State.Downloading, "", last = p); }
                }
                if (!Same(to, e)) throw new InvalidDataException(e.path + " arrived damaged.");
            }
        });
        await File.WriteAllTextAsync(Marker + ".tmp", JsonSerializer.Serialize(new Staged(r.Version.ToString(), want, back))); File.Move(Marker + ".tmp", Marker, true);
    }

    /// <summary>Turns a listed path into a real one, refusing anything outside the app or inside the user's own data.</summary>
    static string Target(string root, string path)
    {
        var full = Path.GetFullPath(Path.Combine(root, path)); var baseDir = Path.TrimEndingDirectorySeparator(root) + Path.DirectorySeparatorChar; var top = path.Split('/', '\\')[0];
        if (!full.StartsWith(baseDir, StringComparison.OrdinalIgnoreCase) || path.Contains(':') || path.Split('/', '\\').Any(x => x is "" or "." or "..") || top.ToLowerInvariant() is "data" or "update" or "portable") throw new InvalidDataException("The update listed a file it shouldn't touch.");
        return full;
    }

    static bool Same(string file, Entry e)
    {
        var i = new FileInfo(file); if (!i.Exists || i.Length != e.size) return false;
        using var f = i.OpenRead(); return Convert.ToHexString(SHA256.HashData(f)).Equals(e.sha256, StringComparison.OrdinalIgnoreCase);
    }

    static bool CanWrite() { try { Directory.CreateDirectory(Work); var t = Path.Combine(Work, "test"); File.WriteAllText(t, ""); File.Delete(t); return true; } catch { return false; } }
    static void Wipe(string dir) { try { if (Directory.Exists(dir)) Directory.Delete(dir, true); } catch { } }

    static Staged? Read() { try { return JsonSerializer.Deserialize<Staged>(File.ReadAllText(Marker)); } catch { return null; } }

    /// <summary>Opens a fresh copy that waits for this one to close. It installs the update on its way up.</summary>
    public static bool Reopen(IEnumerable<string> args) { try { Process.Start(Launch(args)); return true; } catch { return false; } }
    static ProcessStartInfo Launch(IEnumerable<string> args)
    {
        var p = new ProcessStartInfo(Path.Combine(App, "ToastiMedia.exe")) { WorkingDirectory = App }; p.ArgumentList.Add("--after=" + Environment.ProcessId); foreach (var a in args) p.ArgumentList.Add(a); return p;
    }

    /// <summary>Runs first thing in Main, before the window or video engine load. Returns true when a new copy was started and this one should end.</summary>
    public static bool AtStart(string[] args, bool allowed)
    {
        if (args.FirstOrDefault(a => a.StartsWith("--after=")) is { } w && int.TryParse(w[8..], out var pid)) try { using var p = Process.GetProcessById(pid); p.WaitForExit(20000); } catch { }
        if (!Directory.Exists(Work) && !File.Exists(Repair)) return false;
        using var one = new Mutex(false, "ToastiMedia-update-" + Convert.ToHexString(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(App.ToLowerInvariant())))[..16]);
        bool mine; try { mine = one.WaitOne(30000); } catch (AbandonedMutexException) { mine = true; }
        if (!mine) return false;
        try
        {
            // A copy that has just closed can stay listed for a moment.
            for (int t = 0; Others(); t++) { if (t == 20) return false; Thread.Sleep(150); }
            if (File.Exists(Journal))
            {
                // This process may already hold a mix of old and new files, so continue in a clean one.
                var again = Launch(args.Where(a => !a.StartsWith("--after="))); if (!Restore()) return false;
                try { Process.Start(again); return true; } catch { return false; }
            }
            var s = Read();
            if (s == null || !allowed && !s.back || !Version.TryParse(s.version, out var v) || (s.back ? v >= Current : v <= Current)) { Wipe(Work); return false; }
            try { if (!s.files.All(f => Same(Target(New, f.path), f))) { Wipe(Work); return false; } } catch { Wipe(Work); return false; }
            // Everything the relaunch needs is loaded now, while the files on disk still match this process.
            var go = Launch(args.Where(a => !a.StartsWith("--after="))); System.Runtime.CompilerServices.RuntimeHelpers.RunClassConstructor(typeof(System.ComponentModel.Win32Exception).TypeHandle);
            if (!Swap(s)) return false;
            try { Process.Start(go); return true; } catch { return false; }
        }
        finally { one.ReleaseMutex(); }
    }

    static bool Others()
    {
        foreach (var p in Process.GetProcessesByName("ToastiMedia")) using (p)
            if (p.Id != Environment.ProcessId) try { if (!p.HasExited && string.Equals(p.MainModule?.FileName, Environment.ProcessPath, StringComparison.OrdinalIgnoreCase)) return true; } catch { }
        return false;
    }

    /// <summary>Virus scanners hold new files for a moment, so give each move a few seconds.</summary>
    static void Move(string a, string b)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(b)!);
        for (int t = 0; ; t++) try { File.Move(a, b, true); return; } catch (Exception e) when (t < 15 && e is UnauthorizedAccessException or IOException and not FileNotFoundException) { Thread.Sleep(200); }
    }

    static bool Swap(Staged s)
    {
        try
        {
            Wipe(Old); Directory.CreateDirectory(Old);
            // If power is lost partway the app may not open to fix itself, so leave something outside it that can.
            File.WriteAllText(Repair, "@echo off\r\ncd /d \"%~dp0\"\r\nrobocopy update\\old . /E /MOV /R:5 /W:1 >nul\r\ndel update\\swapping\r\nstart \"\" ToastiMedia.exe\r\ndel \"%~f0\"\r\n");
            File.WriteAllText(Journal, s.version); File.Delete(Marker);
            foreach (var f in s.files) { string at = Target(App, f.path); if (File.Exists(at)) Move(at, Target(Old, f.path)); Move(Target(New, f.path), at); }
            File.Delete(Journal); File.Delete(Repair); return true;
        }
        catch (Exception e)
        {
            Restore(); try { File.WriteAllText(FailNote, $"Version {s.version} couldn't be installed: {e.Message.TrimEnd('.')}. Download it from its page."); } catch { }
            return false;
        }
    }

    /// <summary>Puts every old file back. Keeps the backup if anything is still stuck, and tries again next start.</summary>
    static bool Restore()
    {
        try { if (Directory.Exists(Old)) foreach (var f in Directory.GetFiles(Old, "*", SearchOption.AllDirectories))
                {
                    // Files in use can be moved aside but not overwritten.
                    var to = Path.Combine(App, Path.GetRelativePath(Old, f)); if (File.Exists(to)) Move(to, Path.Combine(Work, "aside", Guid.NewGuid().ToString("N"))); Move(f, to);
                } File.Delete(Journal); File.Delete(Repair); return true; }
        catch { return false; }
    }

    /// <summary>What went wrong last time, shown once at start.</summary>
    public static bool FailedBefore => File.Exists(FailNote);
}

/// <summary>Reads a remote file as if it were local, asking the server only for the parts that are used.</summary>
sealed class RangeStream : Stream
{
    const int Block = 1 << 19; readonly HttpClient _http; readonly string _url; readonly long _len; long _pos, _at = -1; byte[] _buf = [];
    public RangeStream(HttpClient http, string url) { (_http, _url) = (http, url); (_buf, _len) = Get(0, 0); _buf = []; }

    (byte[], long) Get(long from, long to)
    {
        for (int t = 0; ; t++)
            try
            {
                using var q = new HttpRequestMessage(HttpMethod.Get, _url); q.Headers.Range = new RangeHeaderValue(from, to);
                using var r = _http.Send(q, HttpCompletionOption.ResponseContentRead); r.EnsureSuccessStatusCode();
                if (r.StatusCode != HttpStatusCode.PartialContent || r.Content.Headers.ContentRange is not { Length: { } n } c || c.From != from) throw new InvalidDataException("The server can't send parts of the update.");
                using var m = new MemoryStream(); using (var s = r.Content.ReadAsStream()) s.CopyTo(m);
                if (m.Length != to - from + 1) throw new IOException("The connection dropped."); return (m.ToArray(), n);
            }
            catch (Exception e) when (t < 3 && e is HttpRequestException or IOException or TaskCanceledException) { Thread.Sleep(1000 << t); }
    }

    public override int Read(Span<byte> b)
    {
        if (_pos >= _len || b.Length == 0) return 0;
        if (_at < 0 || _pos < _at || _pos >= _at + _buf.Length) { _buf = Get(_pos, Math.Min(_len, _pos + Block) - 1).Item1; _at = _pos; }
        int o = (int)(_pos - _at), n = Math.Min(b.Length, _buf.Length - o); _buf.AsSpan(o, n).CopyTo(b); _pos += n; return n;
    }

    public override int Read(byte[] b, int o, int n) => Read(b.AsSpan(o, n));
    public override long Seek(long o, SeekOrigin w) => _pos = w switch { SeekOrigin.Begin => o, SeekOrigin.Current => _pos + o, _ => _len + o };
    public override bool CanRead => true; public override bool CanSeek => true; public override bool CanWrite => false;
    public override long Length => _len; public override long Position { get => _pos; set => _pos = value; }
    public override void Flush() { }
    public override void SetLength(long v) => throw new NotSupportedException();
    public override void Write(byte[] b, int o, int n) => throw new NotSupportedException();
}
