using System.Text.Json;

namespace ToastiMedia;

public sealed record Catalog(Addon Addon, string Type, string Id, string Name, bool Search, bool Skip, string? NeedsExtra)
{ public override string ToString() => $"{Name} · {Type}"; }
public sealed record MetaCard(string Id, string Type, string Name, string? Poster, string? Year);
public sealed record Episode(string Id, string Title, int Season, int Number);
public sealed record MetaFull(MetaCard Card, string? Description, string? Background, string? Info, List<Episode> Episodes);
public sealed record StreamItem(string Addon, string Title, string? Url, string? External, bool Torrent, Dictionary<string, string>? Headers);
public sealed record OnlineSub(string Url, string Lang, string Addon);

public sealed class Addon
{
    public required string Url { get; init; }       // manifest address
    public string Base => Url[..Url.LastIndexOf('/')];
    public required string Name { get; init; }
    public string Description { get; init; } = "";
    public string Version { get; init; } = "";
    public bool Configurable { get; init; }
    public List<Catalog> Catalogs { get; } = new();
    public List<(string Name, string[] Types, string[]? Prefixes)> Resources { get; } = new();

    public bool Has(string res, string type, string id) => Resources.Any(r => r.Name == res && (r.Types.Length == 0 || r.Types.Contains(type)) && (r.Prefixes == null || r.Prefixes.Length == 0 || r.Prefixes.Any(id.StartsWith)));
}

/// <summary>Client for the open Stremio addon protocol (manifest, catalog, meta, stream, subtitles). Ships with no addons.</summary>
public static class Stremio
{
    static readonly HttpClient Http = new(new SocketsHttpHandler { AutomaticDecompression = System.Net.DecompressionMethods.All, PooledConnectionLifetime = TimeSpan.FromMinutes(5), ConnectTimeout = TimeSpan.FromSeconds(8) })
    { Timeout = TimeSpan.FromSeconds(20), MaxResponseContentBufferSize = 16 << 20, DefaultRequestHeaders = { { "User-Agent", "ToastiMedia" } } };

    static bool Web(string? u) => Uri.TryCreate(u, UriKind.Absolute, out var x) && x.Scheme is "http" or "https";

    public static string Normalize(string input)
    {
        var u = input.Trim();
        if (u.StartsWith("stremio://", StringComparison.OrdinalIgnoreCase)) u = "https://" + u[10..];
        if (!u.Contains("://")) u = "https://" + u;
        if (!u.Split('?')[0].EndsWith("/manifest.json")) u = u.TrimEnd('/') + "/manifest.json";
        return u.Split('?')[0];
    }

    static string? S(JsonElement e, string k) => e.ValueKind == JsonValueKind.Object && e.TryGetProperty(k, out var v) ? v.ValueKind switch { JsonValueKind.String => v.GetString(), JsonValueKind.Number => v.GetRawText(), _ => null } : null;
    static IEnumerable<JsonElement> Arr(JsonElement e, string k) => e.ValueKind == JsonValueKind.Object && e.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.Array ? v.EnumerateArray() : [];
    static string[] Strs(JsonElement e, string k) => Arr(e, k).Where(x => x.ValueKind == JsonValueKind.String).Select(x => x.GetString()!).ToArray();
    static async Task<JsonElement> Json(string url, CancellationToken ct = default)
    {
        using var d = JsonDocument.Parse(await Http.GetByteArrayAsync(url, ct));
        return d.RootElement.Clone();
    }

    public static async Task<Addon> Fetch(string manifestUrl)
    {
        if (!Web(manifestUrl)) throw new ArgumentException("That isn't a web address.");
        return Parse(manifestUrl, await Json(manifestUrl));
    }

    public static Addon Parse(string manifestUrl, JsonElement m)
    {
        if (S(m, "id") == null || S(m, "name") == null) throw new FormatException("That address isn't a Stremio addon.");
        bool conf = m.TryGetProperty("behaviorHints", out var bh) && bh.ValueKind == JsonValueKind.Object && bh.TryGetProperty("configurable", out var c0) && c0.ValueKind == JsonValueKind.True;
        var a = new Addon { Url = manifestUrl, Name = S(m, "name")!, Description = S(m, "description") ?? "", Version = S(m, "version") ?? "", Configurable = conf };
        var types = Strs(m, "types"); var pre = m.TryGetProperty("idPrefixes", out _) ? Strs(m, "idPrefixes") : null;
        foreach (var r in Arr(m, "resources"))
        {
            if (r.ValueKind == JsonValueKind.String) a.Resources.Add((r.GetString()!, types, pre));
            else if (S(r, "name") is { } n) a.Resources.Add((n, r.TryGetProperty("types", out _) ? Strs(r, "types") : types, r.TryGetProperty("idPrefixes", out _) ? Strs(r, "idPrefixes") : pre));
        }
        foreach (var c in Arr(m, "catalogs"))
        {
            if (S(c, "id") is not { } id || S(c, "type") is not { } type) continue;
            var ex = Arr(c, "extra").Select(x => (Name: S(x, "name") ?? "", Req: x.TryGetProperty("isRequired", out var q) && q.ValueKind == JsonValueKind.True)).ToList();
            ex.AddRange(Strs(c, "extraSupported").Select(x => (x, Strs(c, "extraRequired").Contains(x))));
            a.Catalogs.Add(new(a, type, id, S(c, "name") ?? a.Name, ex.Any(x => x.Name == "search"), ex.Any(x => x.Name == "skip"), ex.Where(x => x.Req).Select(x => x.Name).FirstOrDefault()));
        }
        return a;
    }

    static string E(string s) => Uri.EscapeDataString(s);

    public static async Task<List<MetaCard>> Browse(Catalog c, string? search, int skip, CancellationToken ct)
    {
        var extra = string.Join("&", new[] { string.IsNullOrWhiteSpace(search) ? null : "search=" + E(search), skip > 0 ? "skip=" + skip : null }.Where(x => x != null));
        var j = await Json($"{c.Addon.Base}/catalog/{E(c.Type)}/{E(c.Id)}{(extra == "" ? "" : "/" + extra)}.json", ct);
        return Arr(j, "metas").Where(m => S(m, "id") != null).Select(m => Card(m, c.Type)).ToList();
    }

    static MetaCard Card(JsonElement m, string type) => new(S(m, "id")!, S(m, "type") ?? type, S(m, "name") ?? "Untitled", S(m, "poster") is { } p && Web(p) ? p : null, S(m, "releaseInfo") ?? S(m, "year"));

    public static async Task<MetaFull> Meta(IEnumerable<Addon> addons, MetaCard card, CancellationToken ct)
    {
        foreach (var a in addons.Where(a => a.Has("meta", card.Type, card.Id)))
        {
            try
            {
                var j = await Json($"{a.Base}/meta/{E(card.Type)}/{E(card.Id)}.json", ct);
                if (!j.TryGetProperty("meta", out var m) || m.ValueKind != JsonValueKind.Object) continue;
                int I(JsonElement e, string k) => int.TryParse(S(e, k), out var v) ? v : 0;
                var eps = Arr(m, "videos").Where(v => S(v, "id") != null).Select(v => new Episode(S(v, "id")!, S(v, "title") ?? S(v, "name") ?? "Episode", I(v, "season"), Math.Max(I(v, "episode"), I(v, "number"))))
                    .OrderBy(v => v.Season == 0 ? int.MaxValue : v.Season).ThenBy(v => v.Number).ToList();
                var info = string.Join("  ", new[] { S(m, "releaseInfo"), S(m, "runtime"), S(m, "imdbRating") is { } r ? "IMDb " + r : null, string.Join(", ", Strs(m, "genres").Take(3)) }.Where(x => !string.IsNullOrEmpty(x)));
                return new(S(m, "name") is { } n ? card with { Name = n } : card, S(m, "description"), S(m, "background") is { } bg && Web(bg) ? bg : null, info, eps);
            }
            catch (Exception e) when (e is not OperationCanceledException || !ct.IsCancellationRequested) { }
        }
        return new(card, null, null, card.Year, []);
    }

    /// <summary>Asks every addon at once and reports each one as it answers, so a slow addon never holds up the others.</summary>
    public static Task Streams(IEnumerable<Addon> addons, string type, string id, Action<string, List<StreamItem>, string?> got, CancellationToken ct) =>
        Task.WhenAll(addons.Where(a => a.Has("stream", type, id)).Select(async a =>
        {
            try { var l = ParseStreams(a.Name, await Json($"{a.Base}/stream/{E(type)}/{E(id)}.json", ct)); if (!ct.IsCancellationRequested) got(a.Name, l, null); }
            catch (Exception e) { if (!ct.IsCancellationRequested) got(a.Name, [], e is TaskCanceledException ? "took too long to answer" : "couldn't be reached"); }
        }));

    public static List<StreamItem> ParseStreams(string addon, JsonElement j) => Arr(j, "streams").Select(s =>
    {
        var title = string.Join("\n", new[] { S(s, "name"), S(s, "title") ?? S(s, "description") }.Where(x => !string.IsNullOrWhiteSpace(x)));
        Dictionary<string, string>? h = null;
        if (s.TryGetProperty("behaviorHints", out var b) && b.ValueKind == JsonValueKind.Object && b.TryGetProperty("proxyHeaders", out var ph) && ph.ValueKind == JsonValueKind.Object && ph.TryGetProperty("request", out var rq) && rq.ValueKind == JsonValueKind.Object)
            h = rq.EnumerateObject().Where(x => x.Value.ValueKind == JsonValueKind.String).ToDictionary(x => x.Name, x => x.Value.GetString()!);
        var url = S(s, "url"); var ext = S(s, "externalUrl"); var yt = S(s, "ytId");
        if (yt != null) ext = "https://www.youtube.com/watch?v=" + E(yt);
        bool magnet = url?.StartsWith("magnet:") == true;
        return new StreamItem(addon, title == "" ? "Stream" : title, Web(url) ? url : null, Web(ext) ? ext : null, S(s, "infoHash") != null || magnet, h);
    }).Where(s => s.Url != null || s.External != null || s.Torrent).ToList();

    public static async Task<List<OnlineSub>> Subtitles(IEnumerable<Addon> addons, string type, string id, CancellationToken ct)
    {
        var all = await Task.WhenAll(addons.Where(a => a.Has("subtitles", type, id)).Select(async a =>
        {
            try { return Arr(await Json($"{a.Base}/subtitles/{E(type)}/{E(id)}.json", ct), "subtitles").Where(x => Web(S(x, "url"))).Select(x => new OnlineSub(S(x, "url")!, S(x, "lang") ?? "?", a.Name)).ToList(); }
            catch { return new List<OnlineSub>(); }
        }));
        return all.SelectMany(x => x).ToList();
    }

    static readonly SemaphoreSlim ImgGate = new(6);
    public static async Task<Avalonia.Media.Imaging.Bitmap?> Image(string url, int width, CancellationToken ct)
    {
        await ImgGate.WaitAsync(ct);
        try { using var ms = new MemoryStream(await Http.GetByteArrayAsync(url, ct)); return await Task.Run(() => Avalonia.Media.Imaging.Bitmap.DecodeToWidth(ms, width), ct); }
        catch { return null; }
        finally { ImgGate.Release(); }
    }
}
