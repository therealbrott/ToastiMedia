using System.Text.Json;
using Avalonia.Controls;
using Avalonia.Threading;

namespace ToastiMedia;

/// <summary>Bridges the phone remote to the window. The server only ever sees a prepared JSON string, never live UI objects.</summary>
public sealed partial class MainWindow
{
    RemoteServer? _remote;
    volatile string _state = "{}", _listJson = """{"from":0,"items":[]}""";
    int _sentVersion = -1, _sentIndex = -2; long _lastPush;
    public RemoteServer? Remote => _remote;
    public string RemoteUrl => $"http://{RemoteServer.LanIp()}:{S.RemotePort}/";

    public void StartRemote()
    {
        if (!S.Remote) { _remote?.Stop(); return; }
        if (S.RemoteToken.Length < 32) { S.RemoteToken = RemoteServer.NewToken(); Save(); }
        if (_remote == null) { _remote = new RemoteServer(() => _state, () => _listJson, Command); _remote.ClientsChanged += () => Dispatcher.UIThread.Post(() => _settings?.RemoteChanged()); }
        PushRemote(true); _remote.Start(S.RemotePort, S.RemoteToken);
    }

    void PushRemote(bool force = false)
    {
        if (!S.Remote || !force && (_remote is not { Running: true } || Environment.TickCount64 - _lastPush < 400)) return;
        _lastPush = Environment.TickCount64;
        int ix = List.Index;
        if (_sentVersion != _listVersion || _sentIndex != ix || force)
        {
            // Phones get a window around the current item; ten thousand rows would only choke them.
            int from = Math.Max(0, Math.Min(ix - 200, List.Items.Count - 500));
            _listJson = JsonSerializer.Serialize(new { from, items = List.Items.Skip(from).Take(500).Select(i => i.Title) });
            (_sentVersion, _sentIndex) = (_listVersion, ix);
        }
        var tr = P.Tracks(); var t = Themes.Current;
        _state = JsonSerializer.Serialize(new
        {
            v = 1, name = S.RemoteName, title = _web != null ? _web.PageTitle : P.Idle ? "" : List.Current?.Title ?? "", time = Math.Round(_web?.Time ?? P.Time, 1), duration = Math.Round(_web?.Length ?? P.Duration, 1), paused = _web?.Paused ?? P.Paused, volume = S.Volume, volumeMax = S.VolumeMax, mute = S.Mute,
            fullscreen = WindowState == WindowState.FullScreen, shuffle = S.Shuffle, loop = S.Loop, index = ix, count = List.Items.Count, listVersion = _listVersion,
            subs = tr.Where(x => x.Type == "sub").Select(x => new { id = x.Id.ToString(), label = x.Label, on = x.Selected && S.SubsOn }), audio = tr.Where(x => x.Type == "audio").Select(x => new { id = x.Id.ToString(), label = x.Label, on = x.Selected }),
            theme = new { bg = t.Bg, surface = t.Surface, text = t.Text, accent = t.Accent, heat = S.Heat || Themes.Bread ? "linear-gradient(90deg," + string.Join(",", Themes.HeatStops(t).Select(h => $"#{h.C.R:X2}{h.C.G:X2}{h.C.B:X2} {(int)(h.At * 100)}%")) + ")" : $"linear-gradient({t.Accent},{t.Accent})", toast = S.VolumeBread ?? Themes.Bread ? Themes.ToastStops.Select(h => new[] { h.At, h.C.R, h.C.G, h.C.B }).ToArray() : null, track = Themes.Mix(Avalonia.Media.Color.Parse(t.Surface), Avalonia.Media.Color.Parse(t.Text), .18) is var k ? $"#{k.R:X2}{k.G:X2}{k.B:X2}" : "", on = Themes.Luma(Avalonia.Media.Color.Parse(t.Accent)) > .32 ? "#17120C" : "#FFFFFF" }
        });
    }

    /// <summary>The complete list of things a phone may do. Nothing here can name a file or path.</summary>
    async Task<bool> Command(string cmd, JsonElement v) => await Dispatcher.UIThread.InvokeAsync(() =>
    {
        double N() => v.ValueKind == JsonValueKind.Number ? v.GetDouble() : double.Parse(v.GetString() ?? "", System.Globalization.CultureInfo.InvariantCulture);
        switch (cmd)
        {
            case "toggle": Do("play"); break;
            case "prev": Do("previous"); break;
            case "next" or "back" or "forward" or "mute" or "fullscreen" or "shuffle" or "loop" or "stop": Do(cmd); break;
            case "seek": var s = N(); if (!double.IsFinite(s)) return false; if (_web != null) _web.SeekTo(s); else P.Seek(s); break;
            case "volume": var n = N(); if (!double.IsFinite(n)) return false; SetVolume(n, false); break;
            case "play": int i = (int)N(); if (i < 0 || i >= List.Items.Count) return false; Play(List.Items[i]); break;
            case "sid": var sid = v.GetString() ?? ""; if (sid != "no" && !int.TryParse(sid, out _)) return false; PickSub(sid); break;
            case "aid": var aid = v.GetString() ?? ""; if (!int.TryParse(aid, out _)) return false; P.Mpv.Set("aid", aid); break;
            default: return false;
        }
        PushRemote(true); return true;
    });
}
