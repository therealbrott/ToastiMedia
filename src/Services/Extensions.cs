using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;

namespace ToastiMedia;

/// <summary>Browser extensions offered in Settings. Each is fetched from its maker's own GitHub release when first switched on.</summary>
public static class Extensions
{
    public sealed record Def(string Id, string Name, string About, string Repo, Func<string, bool> Asset);
    public static readonly Def[] All =
    [
        new("ubol", "uBlock Origin Lite", "Blocks ads and trackers. YouTube doesn't allow ad blockers and may complain.", "uBlockOrigin/uBOL-home", n => n.EndsWith(".chromium.zip")),
        new("sponsorblock", "SponsorBlock", "Skips sponsor parts inside YouTube videos.", "ajayyy/SponsorBlock", n => n == "ChromeExtension.zip"),
        new("darkreader", "Dark Reader", "Makes bright websites dark.", "darkreader/darkreader", n => n == "darkreader-chrome-mv3.zip"),
    ];

    static string Root => Path.Combine(Settings.Dir, "extensions");
    public static string Folder(string id) => Path.Combine(Root, id);
    public static bool Have(string id) => File.Exists(Path.Combine(Folder(id), "manifest.json"));

    static string Next(string id) => Folder(id) + ".next";
    static string Tag(string id) => Folder(id) + ".tag";

    public static async Task Get(Def d) { await Download(d, false); Install(d.Id); }

    /// <summary>Gets newer versions of the switched-on extensions, at most weekly. They go in the next time the browser starts, because the running one is using the current files.</summary>
    public static async Task FetchUpdates(IEnumerable<string> ids)
    {
        foreach (var d in All.Where(d => ids.Contains(d.Id) && Have(d.Id)).ToList())
            try { if (!File.Exists(Tag(d.Id)) || DateTime.UtcNow - File.GetLastWriteTimeUtc(Tag(d.Id)) > TimeSpan.FromDays(7)) await Download(d, true); } catch { }
    }

    public static void ApplyUpdates() { foreach (var d in All) try { if (Directory.Exists(Next(d.Id))) Install(d.Id); } catch { } }

    static void Install(string id)
    {
        var to = Folder(id); if (!File.Exists(Path.Combine(Next(id), "manifest.json"))) return;
        if (Directory.Exists(to)) Directory.Delete(to, true); Directory.Move(Next(id), to);
    }

    static async Task Download(Def d, bool onlyNew)
    {
        using var http = new HttpClient { Timeout = TimeSpan.FromMinutes(3) }; http.DefaultRequestHeaders.UserAgent.ParseAdd("ToastiMedia");
        using var j = JsonDocument.Parse(await http.GetStringAsync($"https://api.github.com/repos/{d.Repo}/releases/latest")); var tag = j.RootElement.GetProperty("tag_name").GetString() ?? "";
        if (onlyNew && File.Exists(Tag(d.Id)) && File.ReadAllText(Tag(d.Id)) == tag) { File.SetLastWriteTimeUtc(Tag(d.Id), DateTime.UtcNow); return; }
        var a = j.RootElement.GetProperty("assets").EnumerateArray().FirstOrDefault(x => d.Asset(x.GetProperty("name").GetString()!)); if (a.ValueKind != JsonValueKind.Object) throw new InvalidDataException("its maker has no download for this browser right now");
        var url = a.GetProperty("browser_download_url").GetString()!; if (!url.StartsWith($"https://github.com/{d.Repo}/releases/download/", StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("the download isn't on its maker's page");
        var data = await http.GetByteArrayAsync(url);
        if (!("sha256:" + Convert.ToHexString(SHA256.HashData(data))).Equals(a.GetProperty("digest").GetString(), StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("the download didn't match its checksum");
        var tmp = Folder(d.Id) + ".new"; if (Directory.Exists(tmp)) Directory.Delete(tmp, true);
        await Task.Run(() => { using var z = new ZipArchive(new MemoryStream(data)); z.ExtractToDirectory(tmp); });
        // Some archives wrap everything in one folder.
        var src = File.Exists(Path.Combine(tmp, "manifest.json")) ? tmp : Directory.GetDirectories(tmp).FirstOrDefault(x => File.Exists(Path.Combine(x, "manifest.json"))) ?? throw new InvalidDataException("the download isn't an extension");
        if (Directory.Exists(Next(d.Id))) Directory.Delete(Next(d.Id), true); Directory.Move(src, Next(d.Id)); if (Directory.Exists(tmp)) Directory.Delete(tmp, true);
        File.WriteAllText(Tag(d.Id), tag);
    }
}
