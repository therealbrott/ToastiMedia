using System.Runtime.InteropServices;

namespace ToastiMedia;

/// <summary>What Windows shows for the current file.</summary>
public sealed record NowPlaying(string Title, string Artist, string Album, bool Paused, double Time, double Length, double Speed, bool Next, bool Previous, bool Shuffle, string Loop);

/// <summary>
/// Makes ToastiMedia a Windows media source, so the taskbar, the volume pop-up, the lock screen and keyboard and headset buttons can show and control it.
/// Talks to the system interface directly, because the official wrapper would add 25 MB to the download.
/// </summary>
public sealed unsafe class MediaKeys : IDisposable
{
    public enum Button { Play, Pause, Stop, Forward = 4, Rewind, Next, Previous, Seek = 100, Shuffle, Loop }

    static Action<Button, long>? _pressed;
    // One callback object per event for the life of the process, so they need no reference counting.
    static readonly nint OnButton = MakeHandler(0), OnSeek = MakeHandler(1), OnShuffle = MakeHandler(2), OnLoop = MakeHandler(3);
    static readonly Guid Unknown = new("00000000-0000-0000-c000-000000000046"), Agile = new("94ea2b94-e9cc-49e0-c0ff-ee64ca8f5b90"), TimelineId = new("5125316a-c3a2-475b-8507-93534dc88f15");
    static readonly Guid[] Events = [new("0557e996-7b23-5bae-aa81-ea0d671143a4"), new("44e34f15-bdc0-50a7-ace4-39e91fb753f1"), new("17ecea80-27e4-5dae-abb4-c858ad1c5307"), new("a6214bde-02d5-55b3-ab0d-c6031be70da1")];

    nint _c, _c2, _up, _music, _music2, _line; long _token, _seekToken, _shuffleToken, _loopToken;
    NowPlaying? _now; long _lineAt; byte[]? _pic;

    [DllImport("combase.dll")] static extern int RoGetActivationFactory(nint name, in Guid iid, out nint factory);
    [DllImport("combase.dll")] static extern int RoActivateInstance(nint name, out nint o);
    [DllImport("combase.dll", CharSet = CharSet.Unicode)] static extern int WindowsCreateString(string s, int len, out nint h);
    [DllImport("combase.dll")] static extern int WindowsDeleteString(nint h);
    [DllImport("shlwapi.dll")] static extern nint SHCreateMemStream(byte* data, uint size);
    [DllImport("shcore.dll")] static extern int CreateRandomAccessStreamOverStream(nint stream, int options, in Guid iid, out nint r);

    static void Ok(int hr) => Marshal.ThrowExceptionForHR(hr);
    static void* Slot(nint o, int i) => (*(void***)o)[i];
    static void Free(ref nint o) { if (o != 0) Marshal.Release(o); o = 0; }
    static void Put(nint o, int slot, int v) => Ok(((delegate* unmanaged<nint, int, int>)Slot(o, slot))(o, v));
    static void PutBool(nint o, int slot, bool v) => Ok(((delegate* unmanaged<nint, byte, int>)Slot(o, slot))(o, v ? (byte)1 : (byte)0));
    static void PutLong(nint o, int slot, long v) => Ok(((delegate* unmanaged<nint, long, int>)Slot(o, slot))(o, v));
    static void PutPtr(nint o, int slot, nint v) => Ok(((delegate* unmanaged<nint, nint, int>)Slot(o, slot))(o, v));
    static void PutText(nint o, int slot, string v) => Named(v, h => PutPtr(o, slot, h));
    static nint Get(nint o, int slot) { nint r; Ok(((delegate* unmanaged<nint, nint*, int>)Slot(o, slot))(o, &r)); return r; }
    static nint As(nint o, in Guid iid) { Ok(Marshal.QueryInterface(o, iid, out var r)); return r; }
    static long Listen(nint o, int slot, nint handler) { long t; Ok(((delegate* unmanaged<nint, nint, long*, int>)Slot(o, slot))(o, handler, &t)); return t; }
    static void Named(string s, Action<nint> use) { Ok(WindowsCreateString(s, s.Length, out var h)); try { use(h); } finally { WindowsDeleteString(h); } }
    static nint Factory(string name, Guid iid) { nint f = 0; Named(name, h => Ok(RoGetActivationFactory(h, iid, out f))); return f; }

    /// <summary>The callback arrives on a Windows thread. Its number is a position in milliseconds, on or off, or a loop mode.</summary>
    public MediaKeys(nint window, Action<Button, long> pressed)
    {
        nint f = Factory("Windows.Media.SystemMediaTransportControls", new("ddb0472d-c911-4a1f-86d9-dc3d71a95f5a")), made = 0;
        try
        {
            var iid = new Guid("99fa3ff4-1742-42a6-902e-087d41f965ec"); nint c;
            Ok(((delegate* unmanaged<nint, nint, Guid*, nint*, int>)Slot(f, 6))(f, window, &iid, &c)); _c = c;
            _c2 = As(_c, new("ea98d2f6-7f3c-4af2-a586-72889808efb1"));
            // Always "music": it is the only kind whose second line every media widget shows.
            _up = Get(_c, 8); Put(_up, 7, 1); _music = Get(_up, 12); _music2 = As(_music, new("00368462-97d3-44b9-b00f-008afcefaf18"));
            Named("Windows.Media.SystemMediaTransportControlsTimelineProperties", h => Ok(RoActivateInstance(h, out made))); _line = As(made, TimelineId);
            foreach (var slot in new[] { 13, 15, 17, 21, 23 }) PutBool(_c, slot, true);
            _pressed = pressed; _token = Listen(_c, 32, OnButton); _seekToken = Listen(_c2, 13, OnSeek); _shuffleToken = Listen(_c2, 17, OnShuffle); _loopToken = Listen(_c2, 19, OnLoop);
        }
        catch { Dispose(); throw; }
        finally { Free(ref f); Free(ref made); }
    }

    /// <summary>Safe to call often: only what changed is passed on.</summary>
    public void Show(NowPlaying? n)
    {
        if (_c == 0) return; var was = _now; _now = n;
        if (n == null) { if (was != null) { Put(_c, 7, 0); PutBool(_c, 11, false); _pic = null; Ok(((delegate* unmanaged<nint, int>)Slot(_up, 16))(_up)); Put(_up, 7, 1); } return; }
        if (was == null) PutBool(_c, 11, true);
        if (was?.Next != n.Next) PutBool(_c, 27, n.Next); if (was?.Previous != n.Previous) PutBool(_c, 25, n.Previous);
        if (was?.Shuffle != n.Shuffle) PutBool(_c2, 9, n.Shuffle); if (was?.Loop != n.Loop) Put(_c2, 7, n.Loop == "one" ? 1 : n.Loop == "all" ? 2 : 0);
        if (was?.Speed != n.Speed) Ok(((delegate* unmanaged<nint, double, int>)Slot(_c2, 11))(_c2, n.Speed));
        if (was?.Title != n.Title || was.Artist != n.Artist || was.Album != n.Album) { PutText(_music, 7, n.Title); PutText(_music, 11, n.Artist); PutText(_music2, 7, n.Album); Update(); }
        if (was?.Paused != n.Paused) Put(_c, 7, n.Paused ? 4 : 3);
        // Windows moves the position along by itself, so it only needs a nudge now and then, or after a jump.
        long at = Environment.TickCount64; double guess = was == null ? -9 : was.Time + (was.Paused ? 0 : (at - _lineAt) / 1000.0 * was.Speed);
        if (was == null || was.Length != n.Length || was.Paused != n.Paused || was.Speed != n.Speed || at - _lineAt > 5000 || Math.Abs(guess - n.Time) > 1.5)
        {
            static long T(double s) => (long)(Math.Clamp(s, 0, 8e6) * 1e7);
            PutLong(_line, 7, 0); PutLong(_line, 9, T(n.Length)); PutLong(_line, 11, 0); PutLong(_line, 13, T(n.Length)); PutLong(_line, 15, T(Math.Min(n.Time, n.Length)));
            PutPtr(_c2, 12, _line); _lineAt = at;
        }
        else _now = n with { Time = was.Time };
    }

    /// <summary>A PNG or JPEG, or null for no picture.</summary>
    public void Picture(byte[]? data)
    {
        if (_c == 0 || ReferenceEquals(data, _pic)) return; _pic = data;
        nint mem = 0, stream = 0, f = 0, r = 0;
        try
        {
            if (data != null)
            {
                fixed (byte* p = data) mem = SHCreateMemStream(p, (uint)data.Length); if (mem == 0) return;
                Ok(CreateRandomAccessStreamOverStream(mem, 0, new("905a0fe1-bc53-11df-8c49-001e4fc686da"), out stream));
                f = Factory("Windows.Storage.Streams.RandomAccessStreamReference", new("857309dc-3fbf-4e7d-986f-ef3b1a07a964"));
                Ok(((delegate* unmanaged<nint, nint, nint*, int>)Slot(f, 8))(f, stream, &r));
            }
            PutPtr(_up, 11, r); Update();
        }
        finally { Free(ref r); Free(ref f); Free(ref stream); Free(ref mem); }
    }

    void Update() => Ok(((delegate* unmanaged<nint, int>)Slot(_up, 17))(_up));

    public void Dispose()
    {
        _pressed = null;
        static void Drop(nint o, int slot, ref long t) { if (o != 0 && t != 0) _ = ((delegate* unmanaged<nint, long, int>)Slot(o, slot))(o, t); t = 0; }
        Drop(_c, 33, ref _token); Drop(_c2, 14, ref _seekToken); Drop(_c2, 18, ref _shuffleToken); Drop(_c2, 20, ref _loopToken);
        if (_c != 0) try { PutBool(_c, 11, false); } catch { }
        Free(ref _line); Free(ref _music2); Free(ref _music); Free(ref _up); Free(ref _c2); Free(ref _c);
    }

    static nint MakeHandler(int kind)
    {
        var p = (void**)NativeMemory.Alloc(6, (nuint)sizeof(void*)); p[0] = p + 2; p[1] = (void*)kind;
        p[2] = (delegate* unmanaged<nint, Guid*, nint*, int>)&Query; p[3] = p[4] = (delegate* unmanaged<nint, uint>)&Count; p[5] = (delegate* unmanaged<nint, nint, nint, int>)&Invoke;
        return (nint)p;
    }

    [UnmanagedCallersOnly] static uint Count(nint _) => 1;
    [UnmanagedCallersOnly] static int Query(nint me, Guid* iid, nint* r)
    {
        bool mine = *iid == Unknown || *iid == Agile || *iid == Events[((nint*)me)[1]];
        *r = mine ? me : 0; return mine ? 0 : unchecked((int)0x80004002);
    }
    [UnmanagedCallersOnly] static int Invoke(nint me, nint sender, nint args)
    {
        try
        {
            // Every one of these events carries a single value of up to 8 bytes.
            long v = 0; if (((delegate* unmanaged<nint, long*, int>)Slot(args, 6))(args, &v) < 0) return 0;
            switch ((int)((nint*)me)[1])
            {
                case 0: _pressed?.Invoke((Button)(int)v, 0); break;
                case 1: _pressed?.Invoke(Button.Seek, v / 10000); break;
                case 2: _pressed?.Invoke(Button.Shuffle, v & 1); break;
                case 3: _pressed?.Invoke(Button.Loop, (int)v); break;
            }
        }
        catch { }
        return 0;
    }
}
