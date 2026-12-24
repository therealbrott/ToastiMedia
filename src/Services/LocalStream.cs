using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;

namespace ToastiMedia;

/// <summary>Hands one unfinished download to the player over a private address that only this PC can reach.</summary>
public sealed class LocalStream : IDisposable
{
    readonly TcpListener _tcp = new(IPAddress.Loopback, 0); readonly Stream _src; readonly long _size;
    readonly string _path = "/" + Convert.ToHexString(RandomNumberGenerator.GetBytes(16)); readonly CancellationTokenSource _cts = new(); readonly SemaphoreSlim _one = new(1);
    public string Url { get; }

    public LocalStream(Stream src, long size)
    {
        _src = src; _size = size; _tcp.Start(); Url = $"http://127.0.0.1:{((IPEndPoint)_tcp.LocalEndpoint).Port}{_path}"; _ = Accept();
    }

    async Task Accept()
    {
        try { while (true) { var c = await _tcp.AcceptTcpClientAsync(_cts.Token); _ = Task.Run(async () => { try { using (c) await Serve(c); } catch { } }); } } catch { }
    }

    async Task Serve(TcpClient c)
    {
        var net = c.GetStream(); var buf = new byte[128 * 1024]; int n = 0; string head;
        using (var t = CancellationTokenSource.CreateLinkedTokenSource(_cts.Token))
        {
            t.CancelAfter(5000);
            while (true)
            {
                int r = await net.ReadAsync(buf.AsMemory(n, 8192 - n), t.Token); if (r == 0) return; n += r;
                head = Encoding.ASCII.GetString(buf, 0, n); if (head.Contains("\r\n\r\n")) break; if (n >= 8192) return;
            }
        }
        var lines = head.Split("\r\n"); var req = lines[0].Split(' ');
        Task Say(string s) => net.WriteAsync(Encoding.ASCII.GetBytes("HTTP/1.1 " + s + "\r\nConnection: close\r\n\r\n"), _cts.Token).AsTask();
        if (req.Length < 2 || req[1] != _path || req[0] is not ("GET" or "HEAD")) { await Say("404 Not Found\r\nContent-Length: 0"); return; }
        long from = 0, to = _size - 1; var range = lines.FirstOrDefault(l => l.StartsWith("Range: bytes=", StringComparison.OrdinalIgnoreCase));
        if (range != null)
        {
            var p = range[13..].Trim().Split('-'); long N(string x) => long.TryParse(x, NumberStyles.None, CultureInfo.InvariantCulture, out var v) ? v : -1;
            long a = N(p[0]), b = p.Length > 1 ? N(p[1]) : -1;
            if (a < 0 && b > 0) from = Math.Max(0, _size - b); else { from = a; if (b >= 0) to = Math.Min(to, b); }
            if (from < 0 || from > to) { await Say($"416 Range Not Satisfiable\r\nContent-Range: bytes */{_size}\r\nContent-Length: 0"); return; }
        }
        await Say((range == null ? "200 OK" : $"206 Partial Content\r\nContent-Range: bytes {from}-{to}/{_size}") + $"\r\nAccept-Ranges: bytes\r\nContent-Type: application/octet-stream\r\nContent-Length: {to - from + 1}");
        if (req[0] == "HEAD") return;
        while (from <= to)
        {
            int got = 0; await _one.WaitAsync(_cts.Token);
            // Wait in short turns, so a reader stuck on a missing piece can't block one that jumped elsewhere.
            try { using var t = CancellationTokenSource.CreateLinkedTokenSource(_cts.Token); t.CancelAfter(500); _src.Position = from; got = await _src.ReadAsync(buf.AsMemory(0, (int)Math.Min(buf.Length, to - from + 1)), t.Token); }
            catch (OperationCanceledException) when (!_cts.IsCancellationRequested) { }
            finally { _one.Release(); }
            if (got > 0) { await net.WriteAsync(buf.AsMemory(0, got), _cts.Token); from += got; }
            else { if (c.Client.Poll(0, SelectMode.SelectRead) && c.Client.Available == 0) return; await Task.Delay(20, _cts.Token); }
        }
    }

    public void Dispose() { _cts.Cancel(); try { _tcp.Stop(); } catch { } try { _src.Dispose(); } catch { } }
}
