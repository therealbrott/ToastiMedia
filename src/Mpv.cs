using System.Runtime.InteropServices;
using System.Text;

// Load native code only from the app's own folder and Windows, never from whatever folder a video was opened in.
[assembly: DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory | DllImportSearchPath.System32)]

namespace ToastiMedia;

/// <summary>Raw libmpv entry points. See mpv/client.h and mpv/render.h.</summary>
internal static unsafe partial class LibMpv
{
    const string Dll = "libmpv-2.dll";

    [LibraryImport(Dll)] public static partial nint mpv_create();
    [LibraryImport(Dll)] public static partial int mpv_initialize(nint h);
    [LibraryImport(Dll)] public static partial void mpv_terminate_destroy(nint h);
    [LibraryImport(Dll)] public static partial void mpv_wakeup(nint h);
    [LibraryImport(Dll)] public static partial void mpv_free(nint p);
    [LibraryImport(Dll)] public static partial nint mpv_error_string(int e);
    [LibraryImport(Dll, StringMarshalling = StringMarshalling.Utf8)] public static partial int mpv_set_option_string(nint h, string n, string v);
    [LibraryImport(Dll, StringMarshalling = StringMarshalling.Utf8)] public static partial int mpv_set_property_string(nint h, string n, string v);
    [LibraryImport(Dll, StringMarshalling = StringMarshalling.Utf8)] public static partial nint mpv_get_property_string(nint h, string n);
    [LibraryImport(Dll, StringMarshalling = StringMarshalling.Utf8)] public static partial int mpv_observe_property(nint h, ulong id, string n, int fmt);
    [LibraryImport(Dll, StringMarshalling = StringMarshalling.Utf8)] public static partial int mpv_request_log_messages(nint h, string level);
    [LibraryImport(Dll)] public static partial int mpv_command(nint h, nint* args);
    [LibraryImport(Dll)] public static partial int mpv_command_async(nint h, ulong id, nint* args);
    [LibraryImport(Dll)] public static partial MpvEvent* mpv_wait_event(nint h, double timeout);

    [LibraryImport(Dll)] public static partial int mpv_render_context_create(out nint ctx, nint h, RenderParam* p);
    [LibraryImport(Dll)] public static partial void mpv_render_context_set_update_callback(nint ctx, nint cb, nint data);
    [LibraryImport(Dll)] public static partial ulong mpv_render_context_update(nint ctx);
    [LibraryImport(Dll)] public static partial int mpv_render_context_render(nint ctx, RenderParam* p);
    [LibraryImport(Dll)] public static partial void mpv_render_context_report_swap(nint ctx);
    [LibraryImport(Dll)] public static partial void mpv_render_context_free(nint ctx);

    [StructLayout(LayoutKind.Sequential)] public struct RenderParam { public int Type; public nint Data; }
    [StructLayout(LayoutKind.Sequential)] public struct MpvEvent { public int Id; public int Error; public ulong UserData; public nint Data; }
    [StructLayout(LayoutKind.Sequential)] public struct EventProperty { public nint Name; public int Format; public nint Data; }
    [StructLayout(LayoutKind.Sequential)] public struct EventLog { public nint Prefix; public nint Level; public nint Text; public int L; }
    [StructLayout(LayoutKind.Sequential)] public struct EventEndFile { public int Reason; public int Error; public long EntryId; }
    [StructLayout(LayoutKind.Sequential)] public struct GlInit { public nint GetProc; public nint Ctx; }
    [StructLayout(LayoutKind.Sequential)] public struct GlFbo { public int Fbo, W, H, Fmt; }
}

public enum EndReason { Eof = 0, Stop = 2, Quit = 3, Error = 4, Redirect = 5 }

/// <summary>One mpv core. Events are raised on a private thread; subscribers marshal to the UI themselves.</summary>
public sealed unsafe class Mpv : IDisposable
{
    internal nint Handle { get; private set; }
    readonly Thread _loop;
    volatile bool _stop;

    public event Action<string, string?>? PropertyChanged;
    public event Action? FileLoaded;
    public event Action<EndReason, string?>? EndFile;
    public event Action<string>? Log;

    public Mpv(IEnumerable<(string, string)> options, string? logLevel = null)
    {
        Handle = LibMpv.mpv_create();
        if (Handle == 0) throw new InvalidOperationException("libmpv could not start");
        foreach (var (k, v) in options) LibMpv.mpv_set_option_string(Handle, k, v);
        int r = LibMpv.mpv_initialize(Handle);
        if (r < 0) throw new InvalidOperationException("libmpv: " + Err(r));
        if (logLevel != null) LibMpv.mpv_request_log_messages(Handle, logLevel);
        _loop = new Thread(Loop) { IsBackground = true, Name = "mpv-events" };
    }

    public void Start() => _loop.Start();
    public void Observe(string name) => LibMpv.mpv_observe_property(Handle, 0, name, 1);

    static string Err(int e) => Marshal.PtrToStringUTF8(LibMpv.mpv_error_string(e)) ?? "error " + e;

    void Loop()
    {
        while (!_stop)
        {
            var ev = LibMpv.mpv_wait_event(Handle, -1);
            switch (ev->Id)
            {
                case 0: break;
                case 1: return;
                case 2:
                    var l = (LibMpv.EventLog*)ev->Data;
                    Log?.Invoke($"[{Marshal.PtrToStringUTF8(l->Prefix)}] {Marshal.PtrToStringUTF8(l->Text)?.TrimEnd()}");
                    break;
                case 7:
                    var e = (LibMpv.EventEndFile*)ev->Data;
                    EndFile?.Invoke((EndReason)e->Reason, e->Error < 0 ? Err(e->Error) : null);
                    break;
                case 8: FileLoaded?.Invoke(); break;
                case 22:
                    var p = (LibMpv.EventProperty*)ev->Data;
                    var name = Marshal.PtrToStringUTF8(p->Name)!;
                    string? val = p->Format == 1 && p->Data != 0 ? Marshal.PtrToStringUTF8(*(nint*)p->Data) : null;
                    PropertyChanged?.Invoke(name, val);
                    break;
            }
        }
    }

    public string? Get(string name)
    {
        if (Handle == 0) return null;
        nint p = LibMpv.mpv_get_property_string(Handle, name);
        if (p == 0) return null;
        var s = Marshal.PtrToStringUTF8(p);
        LibMpv.mpv_free(p);
        return s;
    }

    public bool Set(string name, string value) => Handle != 0 && LibMpv.mpv_set_property_string(Handle, name, value) >= 0;
    public bool Set(string name, double v) => Set(name, v.ToString("0.######"));
    public bool Set(string name, bool v) => Set(name, v ? "yes" : "no");

    /// <summary>Queues a command without waiting, so the UI thread never blocks on the core.</summary>
    public void Cmd(params string[] args) => Run(args, true);
    public bool CmdSync(params string[] args) => Run(args, false) >= 0;

    int Run(string[] args, bool async)
    {
        if (Handle == 0) return -1;
        nint* a = stackalloc nint[args.Length + 1];
        for (int i = 0; i < args.Length; i++) a[i] = Marshal.StringToCoTaskMemUTF8(args[i]);
        a[args.Length] = 0;
        try { return async ? LibMpv.mpv_command_async(Handle, 0, a) : LibMpv.mpv_command(Handle, a); }
        finally { for (int i = 0; i < args.Length; i++) Marshal.FreeCoTaskMem(a[i]); }
    }

    public void Dispose()
    {
        if (Handle == 0) return;
        _stop = true;
        LibMpv.mpv_wakeup(Handle);
        if (_loop.IsAlive) _loop.Join(3000);
        var h = Handle; Handle = 0;
        LibMpv.mpv_terminate_destroy(h);
    }
}
