using System.Runtime.InteropServices;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Win32.Input;

namespace ToastiMedia;

/// <summary>Shortcuts that work while another app is in front. Windows gives each one to a single app, so a shortcut can be refused.</summary>
public sealed class Hotkeys : IDisposable
{
    const int First = 0x5400;
    readonly nint _window; readonly Window _w; readonly Action<string> _run; readonly List<string> _ids = new();
    /// <summary>Actions whose shortcut another program already uses.</summary>
    public readonly HashSet<string> Taken = new();

    /// <summary>Holding these down repeats them. The rest run once per press.</summary>
    static readonly HashSet<string> Repeats = ["volup", "voldown", "back", "forward", "backlong", "forwardlong", "slower", "faster", "frame", "frameback", "subearly", "sublate", "zoomin", "zoomout"];

    [DllImport("user32.dll")] static extern bool RegisterHotKey(nint w, int id, uint mods, uint key);
    [DllImport("user32.dll")] static extern bool UnregisterHotKey(nint w, int id);

    public Hotkeys(Window w, nint window, Action<string> run) { _w = w; _window = window; _run = run; Win32Properties.AddWndProcHookCallback(w, Hook); }

    nint Hook(nint h, uint msg, nint wp, nint lp, ref bool handled)
    {
        if (msg != 0x312 || wp < First || wp >= First + _ids.Count) return 0;
        handled = true; _run(_ids[(int)wp - First]); return 0;
    }

    public void Set(IEnumerable<KeyValuePair<string, string>> keys)
    {
        Clear();
        foreach (var (id, text) in keys)
        {
            if (Parse(text) is not { } k) continue;
            _ids.Add(id); if (!RegisterHotKey(_window, First + _ids.Count - 1, k.Mods | (Repeats.Contains(id) ? 0u : 0x4000u), k.Key)) Taken.Add(id);
        }
    }

    public void Clear() { for (int i = 0; i < _ids.Count; i++) UnregisterHotKey(_window, First + i); _ids.Clear(); Taken.Clear(); }

    /// <summary>Null when the text isn't a shortcut that is safe to take from every other app: plain letters would stop them typing.</summary>
    public static (uint Mods, uint Key)? Parse(string? text)
    {
        if (string.IsNullOrEmpty(text)) return null; uint m = 0; var p = text.Split('+');
        foreach (var x in p[..^1]) { uint v = x switch { "Alt" => 1, "Ctrl" => 2, "Shift" => 4, "Win" => 8, _ => 0 }; if (v == 0) return null; m |= v; }
        if (!Enum.TryParse<Key>(p[^1], out var key) || !Enum.IsDefined(key)) return null;
        bool alone = key is >= Key.F1 and <= Key.F24 or Key.Pause or Key.Scroll or Key.Insert or >= Key.BrowserBack and <= Key.LaunchApplication2;
        // F12 on its own belongs to Windows' debugger and never arrives.
        if ((m & ~4u) == 0 && !alone || m == 0 && key == Key.F12) return null;
        int vk = KeyInterop.VirtualKeyFromKey(key); return vk <= 0 ? null : (m, (uint)vk);
    }

    public void Dispose() { Clear(); try { Win32Properties.RemoveWndProcHookCallback(_w, Hook); } catch { } }
}
