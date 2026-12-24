using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Media.Imaging;
using Avalonia.Platform;

namespace ToastiMedia;

/// <summary>Seek bar previews. A second, tiny, software-only mpv that exists only while previews are in use.</summary>
public sealed unsafe class Thumbnails : IDisposable
{
    const int W = 224, H = 126;
    Mpv? _m; nint _ctx; string? _path;
    readonly object _lock = new();
    readonly AutoResetEvent _go = new(false);
    double _want = -1; bool _dead;
    string? _wantPath;
    public event Action<double, WriteableBitmap>? Ready;

    public Thumbnails() => new Thread(Work) { IsBackground = true, Priority = ThreadPriority.BelowNormal, Name = "thumbs" }.Start();

    public void Request(string path, double t) { lock (_lock) { _wantPath = path; _want = t; } _go.Set(); }
    public void Release() { lock (_lock) { _wantPath = null; _want = -1; } _go.Set(); }

    void Open()
    {
        _m = new Mpv([("vo", "libmpv"), ("config", "no"), ("load-scripts", "no"), ("ytdl", "no"), ("aid", "no"), ("sid", "no"), ("pause", "yes"), ("idle", "yes"),
            ("hwdec", "no"), ("vd-lavc-threads", "2"), ("vd-lavc-skiploopfilter", "all"), ("vd-lavc-fast", "yes"), ("sws-scaler", "fast-bilinear"), ("hr-seek", "no"),
            ("demuxer-max-bytes", "4MiB"), ("demuxer-readahead-secs", "0"), ("keep-open", "always"), ("osd-level", "0"), ("audio", "no")]);
        nint api = Marshal.StringToCoTaskMemUTF8("sw");
        var p = stackalloc LibMpv.RenderParam[2];
        p[0] = new() { Type = 1, Data = api }; p[1] = default;
        if (LibMpv.mpv_render_context_create(out _ctx, _m.Handle, p) < 0) _ctx = 0;
        Marshal.FreeCoTaskMem(api);
        _m.Start();
    }

    void Close()
    {
        if (_ctx != 0) LibMpv.mpv_render_context_free(_ctx);
        _ctx = 0; _m?.Dispose(); _m = null; _path = null;
    }

    void Work()
    {
        while (true)
        {
            _go.WaitOne();
            string? path; double t;
            lock (_lock) { path = _wantPath; t = _want; _want = -1; }
            if (_dead || path == null) { Close(); if (_dead) return; continue; }
            if (t < 0) continue;
            try
            {
                if (_m == null) Open();
                if (_ctx == 0) continue;
                if (_path != path) { _path = path; _m!.Set("start", t); _m.Cmd("loadfile", path); }
                else _m!.Cmd("seek", t.ToString("0.##"), "absolute+keyframes");
                for (int i = 0; i < 150; i++)
                {
                    if ((LibMpv.mpv_render_context_update(_ctx) & 1) != 0) { var b = Draw(); if (b != null) Ready?.Invoke(t, b); break; }
                    lock (_lock) if (_want >= 0 && i > 60 || _wantPath == null) break;
                    Thread.Sleep(10);
                }
            }
            catch { Close(); }
        }
    }

    WriteableBitmap? Draw()
    {
        var bmp = new WriteableBitmap(new PixelSize(W, H), new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Opaque);
        using var fb = bmp.Lock();
        int* size = stackalloc int[] { W, H };
        nuint stride = (nuint)fb.RowBytes; int block = 0;
        nint fmt = Marshal.StringToCoTaskMemUTF8("bgr0");
        var p = stackalloc LibMpv.RenderParam[6];
        p[0] = new() { Type = 17, Data = (nint)size }; p[1] = new() { Type = 18, Data = fmt };
        p[2] = new() { Type = 19, Data = (nint)(&stride) }; p[3] = new() { Type = 20, Data = fb.Address };
        p[4] = new() { Type = 12, Data = (nint)(&block) }; p[5] = default;
        int r = LibMpv.mpv_render_context_render(_ctx, p);
        Marshal.FreeCoTaskMem(fmt);
        if (r < 0) return null;
        for (int y = 0; y < H; y++) { var row = (byte*)fb.Address + y * fb.RowBytes; for (int x = 3; x < W * 4; x += 4) row[x] = 255; }
        return bmp;
    }

    public void Dispose() { _dead = true; _go.Set(); }
}
