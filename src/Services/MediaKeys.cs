using System.Runtime.InteropServices;

namespace ToastiMedia;

/// <summary>
/// Puts ToastiMedia in Windows' own media controls, so keyboard and headset buttons work and the title shows in the volume pop-up.
/// Talks to the system interface directly, because the official wrapper would add 25 MB to the download.
/// </summary>
public sealed unsafe class MediaKeys : IDisposable
{
    public enum Button { Play, Pause, Stop, Next = 6, Previous = 7 }

    static Action<Button>? _pressed; static readonly nint Handler = MakeHandler();
    nint _c, _up; long _token; int _status = -1; string? _title;

    [DllImport("combase.dll")] static extern int RoGetActivationFactory(nint name, in Guid iid, out nint factory);
    [DllImport("combase.dll", CharSet = CharSet.Unicode)] static extern int WindowsCreateString(string s, int len, out nint h);
    [DllImport("combase.dll")] static extern int WindowsDeleteString(nint h);

    static void Ok(int hr) => Marshal.ThrowExceptionForHR(hr);
    static void* Slot(nint o, int i) => (*(void***)o)[i];
    static void Free(ref nint o) { if (o != 0) Marshal.Release(o); o = 0; }
    static void Put(nint o, int slot, int v) => Ok(((delegate* unmanaged<nint, int, int>)Slot(o, slot))(o, v));
    static void PutBool(nint o, int slot, bool v) => Ok(((delegate* unmanaged<nint, byte, int>)Slot(o, slot))(o, v ? (byte)1 : (byte)0));
    static nint Get(nint o, int slot) { nint r; Ok(((delegate* unmanaged<nint, nint*, int>)Slot(o, slot))(o, &r)); return r; }

    /// <summary>The callback arrives on a Windows thread.</summary>
    public MediaKeys(nint window, Action<Button> pressed)
    {
        const string name = "Windows.Media.SystemMediaTransportControls"; nint f = 0;
        Ok(WindowsCreateString(name, name.Length, out var h));
        try
        {
            Ok(RoGetActivationFactory(h, new Guid("ddb0472d-c911-4a1f-86d9-dc3d71a95f5a"), out f));
            var iid = new Guid("99fa3ff4-1742-42a6-902e-087d41f965ec"); nint c;
            Ok(((delegate* unmanaged<nint, nint, Guid*, nint*, int>)Slot(f, 6))(f, window, &iid, &c)); _c = c;
            _up = Get(_c, 8); Put(_up, 7, 2);
            foreach (var slot in new[] { 13, 15, 17, 25, 27 }) PutBool(_c, slot, true);
            _pressed = pressed; long t; Ok(((delegate* unmanaged<nint, nint, long*, int>)Slot(_c, 32))(_c, Handler, &t)); _token = t;
        }
        catch { Dispose(); throw; }
        finally { WindowsDeleteString(h); Free(ref f); }
    }

    public void Show(string? title, bool paused)
    {
        if (_c == 0) return; int st = title == null ? 0 : paused ? 4 : 3;
        if (st != _status) { PutBool(_c, 11, title != null); Put(_c, 7, st); _status = st; }
        if (title == null || title == _title) return; _title = title;
        nint v = Get(_up, 13);
        try { Ok(WindowsCreateString(title, title.Length, out var h)); try { Ok(((delegate* unmanaged<nint, nint, int>)Slot(v, 7))(v, h)); } finally { WindowsDeleteString(h); } }
        finally { Free(ref v); }
        Ok(((delegate* unmanaged<nint, int>)Slot(_up, 17))(_up));
    }

    public void Dispose()
    {
        _pressed = null; if (_c != 0 && _token != 0) _ = ((delegate* unmanaged<nint, long, int>)Slot(_c, 33))(_c, _token);
        _token = 0; if (_c != 0) try { PutBool(_c, 11, false); } catch { } Free(ref _up); Free(ref _c);
    }

    // One callback object for the life of the process, so it needs no reference counting.
    static nint MakeHandler()
    {
        var p = (void**)NativeMemory.Alloc(5, (nuint)sizeof(void*)); p[0] = p + 1;
        p[1] = (delegate* unmanaged<nint, Guid*, nint*, int>)&Query; p[2] = p[3] = (delegate* unmanaged<nint, uint>)&Count; p[4] = (delegate* unmanaged<nint, nint, nint, int>)&Invoke;
        return (nint)p;
    }

    [UnmanagedCallersOnly] static uint Count(nint _) => 1;
    [UnmanagedCallersOnly] static int Query(nint me, Guid* iid, nint* r)
    {
        bool mine = *iid == new Guid("00000000-0000-0000-c000-000000000046") || *iid == new Guid("0557e996-7b23-5bae-aa81-ea0d671143a4") || *iid == new Guid("94ea2b94-e9cc-49e0-c0ff-ee64ca8f5b90");
        *r = mine ? me : 0; return mine ? 0 : unchecked((int)0x80004002);
    }
    [UnmanagedCallersOnly] static int Invoke(nint _, nint sender, nint args)
    {
        try { int b; if (((delegate* unmanaged<nint, int*, int>)Slot(args, 6))(args, &b) >= 0) _pressed?.Invoke((Button)b); } catch { }
        return 0;
    }
}
