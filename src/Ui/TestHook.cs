#if TESTHOOK
using Avalonia.Threading;
using Avalonia.Input;
namespace ToastiMedia;
/// <summary>Test builds only: runs lines dropped into a file, so checks never have to take over the mouse or keyboard.</summary>
public sealed partial class MainWindow
{
    static MonoTorrent.Client.ClientEngine? _seeder;
    /// <summary>Shares a folder with this PC only, slowly, so play-while-downloading can be tested without touching the internet.</summary>
    static async Task Seed(string dir, string torrent)
    {
        await new MonoTorrent.TorrentCreator { PieceLength = 262144 }.CreateAsync(new MonoTorrent.TorrentFileSource(dir), torrent);
        var b = new MonoTorrent.Client.EngineSettingsBuilder { DhtEndPoint = null, AllowPortForwarding = false, AllowLocalPeerDiscovery = false, MaximumUploadRate = 9_000_000, CacheDirectory = torrent + ".cache" };
        b.ListenEndPoints.Clear(); b.ListenEndPoints["ipv4"] = new(System.Net.IPAddress.Loopback, 8398);
        _seeder = new(b.ToSettings()); var m = await _seeder.AddAsync(torrent, Path.GetDirectoryName(dir)!); await m.HashCheckAsync(false); await m.StartAsync(); Console.WriteLine($"seeder {m.State} {m.Progress:0}%");
    }

    void StartHook()
    {
        var f = Path.Combine(Settings.Dir, "cmd.txt");
        KeyDown += (_, e) => Console.WriteLine("key " + Ui.KeyName(e));
        DispatcherTimer.Run(() =>
        {
            if (!File.Exists(f)) return true; string[] l; try { l = File.ReadAllLines(f); File.Delete(f); } catch { return true; }
            var o = new List<string>();
            foreach (var x in l) try
            {
                var a = x.Split('|');
                switch (a[0])
                {
                    case "do": Do(a[1]); break;
                    case "go": ShowSettings(a[1]); break;
                    case "find": ShowSettings(); _settings!.Search(a[1]); break;
                    case "set": var p = typeof(Settings).GetProperty(a[1])!; p.SetValue(S, Convert.ChangeType(a[2], p.PropertyType)); Save(true); break;
                    case "open": Open(a[1].Split('*')); break;
                    case "get": o.Add(a[1] + "=" + P.Mpv.Get(a[1])); break;
                    case "state": o.Add(_state); break;
                    case "hover": Controls(true); _lastMove = Environment.TickCount64 + 8000; Hover(P.Duration * double.Parse(a[1])); break;
                    case "size": Width = double.Parse(a[1]); Height = double.Parse(a[2]); break;
                    case "remote": StartRemote(); break;
                    case "addon": S.Addons.Add(Stremio.Normalize(a[1])); break;
                    case "caps": o.Add($"running={_caps.Running} file={_capsFile}"); break;
                    case "detail": _ = _addons!.Detail(new MetaCard(a[2], a[1], a[3], null, null)); break;
                    case "stream": _addons!.PlayFirst(); break;
                    case "eq": S.Eq = [6, 5, 4, 2, 0, 0, 0, 0, 0, -3]; S.EqOn = true; Save(); break;
                    case "seed": _ = Seed(a[1], a[2]); break;
                    case "tpeer": foreach (var m in Tor.Items) _ = m.AddPeerAsync(new MonoTorrent.PeerInfo(new Uri("ipv4://127.0.0.1:8398"))); break;
                    case "tplay": var tm = Tor.Items[0]; PlayTorrent(tm, tm.Files.First(f => f.Path.EndsWith(a[1]))); break;
                    case "tstate": foreach (var m in Tor.Items) { o.Add($"{m.State} meta={m.HasMetadata} pct={m.PartialProgress:0.0} up={m.Monitor.UploadRate} conns={m.OpenConnections}"); foreach (var f in m.Files) o.Add($"  {f.Path} {f.Priority} {f.BitField.PercentComplete:0}%"); } o.Add("src=" + List.Current?.Source); break;
                    case "tresume": foreach (var m in Tor.Items) _ = Tor.Resume(m); break;
                    case "win": o.Add($"visible={IsVisible} hidden={_hidden} state={WindowState} taskbar={ShowInTaskbar} tray={_tray?.IsVisible} tip={_tray?.ToolTipText} top={Topmost} mini={_mini} {Width}x{Height} at {Position} keys={_keys != null} sleep={SleepText} items={List.Items.Count}"); break;
                    case "close": Close(); break;
                    case "hit": o.Add("hit " + this.InputHitTest(new Avalonia.Point(Width / 2, Height / 2))?.GetType().Name); break;
                    case "minimize": MinimizeOrTray(); break;
                    case "native": WindowState = Avalonia.Controls.WindowState.Minimized; break;
                    case "show": ShowWindow(); break;
                    case "sleep": _sleepAt = DateTime.UtcNow.AddSeconds(1); break;
                    case "upd": o.Add($"{Updater.Now} {Updater.Latest} {Updater.Percent}% {Updater.Detail} btn={_updBtn.IsVisible}:{_updBtn.Content}"); break;
                    case "check": _ = Updater.Check(true); break;
                    case "updnow": UpdateNow(); break;
                    case "pin": o.Add(_remote?.Pin ?? ""); break;
                }
            }
            catch (Exception e) { o.Add("ERR " + x + " " + e); }
            File.WriteAllLines(Path.Combine(Settings.Dir, "out.txt"), o); return true;
        }, TimeSpan.FromMilliseconds(80));
    }
}
#endif
