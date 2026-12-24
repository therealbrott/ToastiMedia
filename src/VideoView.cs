using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.OpenGL;
using Avalonia.OpenGL.Controls;
using Avalonia.Threading;

namespace ToastiMedia;

/// <summary>Draws mpv's output into the Avalonia scene on the GPU, so the UI can sit on top of it.</summary>
public sealed unsafe class VideoView : OpenGlControlBase
{
    readonly Mpv _mpv;
    nint _ctx;
    GCHandle _self;
    int _pending;
    static GlInterface? _gl;

    public long Frames;
    public string? GlInfo;
    public event Action? Ready;

    public VideoView(Mpv mpv) => _mpv = mpv;

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static nint GetProc(nint ctx, nint name) => _gl!.GetProcAddress(Marshal.PtrToStringUTF8(name)!);

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static void OnUpdate(nint data)
    {
        if (GCHandle.FromIntPtr(data).Target is VideoView v && Interlocked.Exchange(ref v._pending, 1) == 0)
            Dispatcher.UIThread.Post(v.RequestNextFrameRendering, DispatcherPriority.Render);
    }

    protected override void OnOpenGlInit(GlInterface gl)
    {
        _gl = gl;
        GlInfo = $"{gl.Renderer} / {gl.Version}";
        var init = new LibMpv.GlInit { GetProc = (nint)(delegate* unmanaged[Cdecl]<nint, nint, nint>)&GetProc };
        nint api = Marshal.StringToCoTaskMemUTF8("opengl");
        var p = stackalloc LibMpv.RenderParam[3];
        p[0] = new() { Type = 1, Data = api };
        p[1] = new() { Type = 2, Data = (nint)(&init) };
        p[2] = default;
        int r = LibMpv.mpv_render_context_create(out _ctx, _mpv.Handle, p);
        Marshal.FreeCoTaskMem(api);
        if (r < 0) { _ctx = 0; GlInfo += " (render init failed " + r + ")"; return; }
        if (!_self.IsAllocated) _self = GCHandle.Alloc(this, GCHandleType.Weak);
        LibMpv.mpv_render_context_set_update_callback(_ctx, (nint)(delegate* unmanaged[Cdecl]<nint, void>)&OnUpdate, GCHandle.ToIntPtr(_self));
        Ready?.Invoke();
    }

    protected override void OnOpenGlRender(GlInterface gl, int fb)
    {
        if (_ctx == 0) return;
        Interlocked.Exchange(ref _pending, 0);
        if ((LibMpv.mpv_render_context_update(_ctx) & 1) != 0) Frames++;
        double s = TopLevel.GetTopLevel(this)?.RenderScaling ?? 1;
        var fbo = new LibMpv.GlFbo { Fbo = fb, W = Math.Max(1, (int)(Bounds.Width * s)), H = Math.Max(1, (int)(Bounds.Height * s)) };
        int flip = 1, block = 0;
        var p = stackalloc LibMpv.RenderParam[4];
        p[0] = new() { Type = 3, Data = (nint)(&fbo) };
        p[1] = new() { Type = 4, Data = (nint)(&flip) };
        p[2] = new() { Type = 12, Data = (nint)(&block) };
        p[3] = default;
        LibMpv.mpv_render_context_render(_ctx, p);
        LibMpv.mpv_render_context_report_swap(_ctx);
    }

    protected override void OnOpenGlDeinit(GlInterface gl) => FreeContext();
    protected override void OnOpenGlLost() { FreeContext(); base.OnOpenGlLost(); }

    void FreeContext()
    {
        if (_ctx == 0) return;
        LibMpv.mpv_render_context_set_update_callback(_ctx, 0, 0);
        LibMpv.mpv_render_context_free(_ctx);
        _ctx = 0;
    }
}
