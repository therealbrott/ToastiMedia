using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace ToastiMedia;

/// <summary>
/// Phone remote. A tiny HTTP server on raw sockets, because HttpListener needs admin rights to accept LAN traffic.
/// Only the remote page itself is public; every API call needs the pairing token. Protocol: docs/REMOTE.md.
/// </summary>
public sealed class RemoteServer(Func<string> state, Func<string> list, Func<string, JsonElement, Task<bool>> command) : IDisposable
{
    TcpListener? _l; CancellationTokenSource? _cts;
    string _token = ""; int _badPins, _clients; long _lockUntil;
    public string Pin { get; private set; } = "";
    public string? Error { get; private set; }
    public bool Running => _l != null;
    public int Clients => _clients;
    public event Action? ClientsChanged;

    void NewPin() => Pin = RandomNumberGenerator.GetInt32(0, 1000000).ToString("D6");
    public static string NewToken() => Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(16));

    /// <summary>The address a phone on the same network can reach: the adapter that has a gateway.</summary>
    public static string LanIp()
    {
        try
        {
            foreach (var n in NetworkInterface.GetAllNetworkInterfaces().Where(n => n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType is not (NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel))
                         .OrderBy(n => n.Description.Contains("virtual", StringComparison.OrdinalIgnoreCase)))
            {
                var p = n.GetIPProperties();
                if (!p.GatewayAddresses.Any(g => g.Address.AddressFamily == AddressFamily.InterNetwork && !g.Address.Equals(IPAddress.Any))) continue;
                var a = p.UnicastAddresses.FirstOrDefault(u => u.Address.AddressFamily == AddressFamily.InterNetwork);
                if (a != null) return a.Address.ToString();
            }
        }
        catch { }
        return "127.0.0.1";
    }

    public void Start(int port, string token)
    {
        Stop();
        _token = token; Error = null; _badPins = 0;
        NewPin();
        try
        {
            var l = new TcpListener(IPAddress.Any, port); l.Start(32); _l = l;
            _cts = new(); _ = Accept(l, _cts.Token);
        }
        catch (Exception e) { _l = null; Error = e is SocketException ? $"Port {port} is already in use. Pick another one." : e.Message; }
    }

    public void Stop() { _cts?.Cancel(); try { _l?.Stop(); } catch { } _l = null; }
    public void Dispose() => Stop();

    async Task Accept(TcpListener l, CancellationToken ct)
    {
        using var gate = new SemaphoreSlim(24);
        while (!ct.IsCancellationRequested)
        {
            TcpClient c;
            try { c = await l.AcceptTcpClientAsync(ct); } catch { break; }
            if (!gate.Wait(0)) { c.Dispose(); continue; }
            _ = Task.Run(async () => { try { using (c) await Serve(c, ct); } catch { } finally { try { gate.Release(); } catch { } } });
        }
    }

    static async Task<string?> Line(Stream s, CancellationToken ct)
    {
        var sb = new StringBuilder(); var b = new byte[1];
        while (sb.Length < 4096) { if (await s.ReadAsync(b, ct) == 0) return null; if (b[0] == '\n') return sb.ToString().TrimEnd('\r'); sb.Append((char)b[0]); }
        return null;
    }

    async Task Serve(TcpClient c, CancellationToken ct)
    {
        c.NoDelay = true;
        using var ns = c.GetStream(); using var s = new BufferedStream(ns, 4096);
        using var to = CancellationTokenSource.CreateLinkedTokenSource(ct); to.CancelAfter(8000);
        var req = (await Line(s, to.Token))?.Split(' ');
        if (req is not { Length: >= 2 }) return;
        int len = 0; string auth = "", host = "";
        for (int i = 0; i < 64; i++)
        {
            var h = await Line(s, to.Token); if (h == null) return; if (h == "") break;
            int k = h.IndexOf(':'); if (k < 0) continue;
            var name = h[..k].Trim().ToLowerInvariant(); var val = h[(k + 1)..].Trim();
            if (name == "content-length") int.TryParse(val, out len);
            if (name == "x-token") auth = val; if (name == "host") host = val;
        }
        // Phones use the address from the QR code. A name here means a website is trying to reach this PC through the browser.
        if (host.Split(':')[0] is var at && at != "localhost" && !IPAddress.TryParse(at, out _)) { await Send(ns, 403, "text/plain", "use the address shown in ToastiMedia"); return; }
        if (len is < 0 or > 65536) { await Send(ns, 413, "text/plain", "too large"); return; }
        var body = new byte[len]; await s.ReadExactlyAsync(body, to.Token);
        string m = req[0], path = req[1].Split('?')[0];

        if (m == "GET" && path == "/") { await Send(ns, 200, "text/html; charset=utf-8", Page()); return; }
        if (m == "GET" && path == "/manifest.json") { await Send(ns, 200, "application/manifest+json", """{"name":"ToastiMedia remote","short_name":"Toasti","display":"standalone","start_url":"/","background_color":"#15110E","theme_color":"#15110E"}"""); return; }
        if (m == "POST" && path == "/api/v1/pair") { await Pair(ns, body); return; }
        if (!path.StartsWith("/api/v1/")) { await Send(ns, 404, "text/plain", "not found"); return; }
        if (!CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(auth), Encoding.UTF8.GetBytes(_token))) { await Send(ns, 401, "application/json", """{"error":"not paired"}"""); return; }

        if (m == "GET" && path == "/api/v1/state") await Send(ns, 200, "application/json", state());
        else if (m == "GET" && path == "/api/v1/list") await Send(ns, 200, "application/json", list());
        else if (m == "GET" && path == "/api/v1/events") await Events(ns, ct);
        else if (m == "POST" && path == "/api/v1/cmd")
        {
            bool ok = false;
            try
            {
                using var d = JsonDocument.Parse(body);
                ok = await command(d.RootElement.GetProperty("cmd").GetString() ?? "", d.RootElement.TryGetProperty("value", out var v) ? v : default);
            }
            catch { }
            await Send(ns, ok ? 200 : 400, "application/json", ok ? """{"ok":true}""" : """{"ok":false}""");
        }
        else await Send(ns, 404, "text/plain", "not found");
    }

    async Task Pair(Stream ns, byte[] body)
    {
        if (Environment.TickCount64 < Interlocked.Read(ref _lockUntil)) { await Send(ns, 429, "application/json", """{"error":"Too many tries. Wait a minute."}"""); return; }
        string? pin = null;
        try { using var d = JsonDocument.Parse(body); pin = d.RootElement.GetProperty("pin").GetString(); } catch { }
        if (pin == Pin) { _badPins = 0; await Send(ns, 200, "application/json", JsonSerializer.Serialize(new { token = _token })); return; }
        if (Interlocked.Increment(ref _badPins) >= 5) { _badPins = 0; NewPin(); Interlocked.Exchange(ref _lockUntil, Environment.TickCount64 + 60000); ClientsChanged?.Invoke(); }
        await Send(ns, 403, "application/json", """{"error":"Wrong code"}""");
    }

    async Task Events(Stream ns, CancellationToken ct)
    {
        await ns.WriteAsync("HTTP/1.1 200 OK\r\nContent-Type: text/event-stream\r\nCache-Control: no-store\r\nConnection: close\r\n\r\n"u8.ToArray(), ct);
        Interlocked.Increment(ref _clients); ClientsChanged?.Invoke();
        try
        {
            string last = ""; int quiet = 0;
            while (!ct.IsCancellationRequested)
            {
                var now = state();
                if (now != last || ++quiet > 20) { await ns.WriteAsync(Encoding.UTF8.GetBytes("data: " + now + "\n\n"), ct); last = now; quiet = 0; }
                await Task.Delay(500, ct);
            }
        }
        finally { Interlocked.Decrement(ref _clients); ClientsChanged?.Invoke(); }
    }

    static string? _page;
    static string Page()
    {
        if (_page != null) return Say(_page);
        using var r = new StreamReader(typeof(RemoteServer).Assembly.GetManifestResourceStream("remote.html")!);
        return Say(_page = r.ReadToEnd());
        static string Say(string p) => L.Arabic ? p.Replace("<html lang=\"en\">", "<html lang=\"ar\">") : p;
    }

    static async Task Send(Stream s, int code, string type, string body)
    {
        var b = Encoding.UTF8.GetBytes(body);
        var head = $"HTTP/1.1 {code} {(code == 200 ? "OK" : "Error")}\r\nContent-Type: {type}\r\nContent-Length: {b.Length}\r\nCache-Control: no-store\r\nX-Content-Type-Options: nosniff\r\nX-Frame-Options: DENY\r\nReferrer-Policy: no-referrer\r\nConnection: close\r\n\r\n";
        await s.WriteAsync(Encoding.UTF8.GetBytes(head)); await s.WriteAsync(b); await s.FlushAsync();
    }
}
