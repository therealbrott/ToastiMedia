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
                    case "hot": Global(a[1]); break;
                    case "parse": foreach (var t in a[1..]) o.Add(t + "=" + Hotkeys.Parse(t)); break;
                    case "cap": o.Add("captured=" + _settings!.CaptureTest(a[1], a[2] == "1", a[3]) + " keys=" + string.Join(",", S.Keys.Select(k => k.Key + ":" + k.Value)) + " hot=" + string.Join(",", S.Hotkeys.Select(k => k.Key + ":" + k.Value))); break;
                    case "wheel": Wheel(null, new PointerWheelEventArgs(this, new Pointer(9, PointerType.Mouse, true), this, default, 0, default, Enum.Parse<KeyModifiers>(a[1]), new Avalonia.Vector(double.Parse(a[3]), double.Parse(a[2])))); break;
                    case "bread": o.Add($"style={S.SeekStyle} asked={S.BreadAsked} before={S.BeforeBread} card={_bread != null}"); break;
                    case "hoverat": { UpdateLayout(); var q = Avalonia.VisualExtensions.TranslatePoint(_hover, new(_hover.Bounds.Width / 2, 0), _root)!.Value.X; var want = Avalonia.VisualExtensions.TranslatePoint(_seek, new(double.Parse(a[1]) * _seek.Bounds.Width, 0), _root)!.Value.X; o.Add($"{a[1]}: mouse {want:0} box centre {q:0} (width {_hover.Bounds.Width:0}, window {_root.Bounds.Width:0}) {_hoverText.Text}"); break; }
                    case "mouseon": BreadPop.Hover = a[1] == "1"; break;
                    case "light": o.Add($"light={S.Light} q={S.Quality} anim={S.Animations} thumbs={S.Thumbnails} pop={S.UpdatePopup} upd={S.Updates}"); break;
                    case "fake": Updater.Fake(Enum.Parse<Updater.State>(a[1]), a[2], a.Length > 3 ? a[3] : "", a.Length > 4 ? int.Parse(a[4]) : 0); break;
                    case "pop": o.Add(_pop == null ? $"no pop (can={CanRestart()} busy={BreadPop.ScreenBusy()} skipped={_skipped} told={S.UpdateTold})" : _pop.Shown); break;
                    case "press": { var pb = ((Avalonia.Controls.Panel)_pop!.Content!).Children.OfType<Avalonia.Controls.Panel>().SelectMany(x => x.Children).OfType<Avalonia.Controls.StackPanel>().SelectMany(x => x.Children).OfType<Avalonia.Controls.StackPanel>().SelectMany(x => x.Children).OfType<Avalonia.Controls.Button>().First(x => (string?)x.Content == a[1]); pb.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Avalonia.Controls.Button.ClickEvent)); break; }
                    case "popshot": { var bm = new Avalonia.Media.Imaging.RenderTargetBitmap(new Avalonia.PixelSize(372, 336)); bm.Render(_pop!); bm.Save(a[1], new Avalonia.Media.Imaging.PngBitmapEncoderOptions()); break; }
                    case "hwnd": o.Add(TryGetPlatformHandle()!.Handle.ToString()); break;
                    case "hots": o.Add("taken=" + string.Join(",", _hot!.Taken)); break;
                    case "keep": if (a.Length == 1) { EndBread(true); break; } goto case "keep2";
                    case "nobread": EndBread(false); break;
                    case "seek": P.Seek(double.Parse(a[1])); break;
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
                    case "older": _ = Dispatcher.UIThread.InvokeAsync(async () => { try { Console.WriteLine("older " + string.Join(",", (await Updater.Older()).Select(x => x.Version))); } catch (Exception e) { Console.WriteLine("older " + e.Message); } }); break;
                    case "goback": _ = Dispatcher.UIThread.InvokeAsync(async () => { bool k = await Updater.GoBack(Version.Parse(a[1])); Console.WriteLine($"goback {a[1]} {k} {Updater.Detail}"); if (k) { S.Updates = "ask"; Save(); UpdateNow(); } }); break;
                    case "keep2": { var n = Settings.Read(File.ReadAllText(a[1])); SettingsPanel.Keep(S, n); o.Add($"own={n.WebOwnExtensions.Count} ext={string.Join(",", n.WebExtensions)} updates={n.Updates} remote={n.Remote} shots={n.ShotFolder} theme={n.Theme}"); var c = Settings.Read(S.ToJson()); SettingsPanel.Keep(new Settings(), c); o.Add("export names this pc: " + c.ToJson().Contains(Environment.UserName + "\\", StringComparison.OrdinalIgnoreCase)); break; }
                    case "private": { var m = new MediaItem { Path = "http://127.0.0.1/x?apikey=SECRET", Title = "p", AddonId = "movie/tt1" }; List.Items.Add(m); List.Select(m, false); SaveSession(); Media.WriteList(a[1], List.Items); o.Add("session " + File.ReadAllText(SessionFile).Contains("SECRET") + ", playlist " + File.ReadAllText(a[1]).Contains("SECRET") + ", cleaned " + WebPanel.Clean("https://site.test/watch?id=5&access_token=SECRET#a=1")); break; }
                    case "web": OpenWeb(a.Length > 1 && a[1] != "" ? a[1] : null); break;
                    case "webst": o.Add($"open={_web != null} url={_web?.Url} title={_web?.PageTitle} t={_web?.Time:0.0}/{_web?.Length:0.0} paused={_web?.Paused} video={_web?.HasVideo} full={_web?.Full} cur={List.Current?.Path} last={_lastPage}"); break;
                    case "js": var jf = a[1]; _ = Task.Run(() => Dispatcher.UIThread.InvokeAsync(async () => Console.WriteLine("js " + await _web!.Eval(jf)))); break;
                    case "exts": _ = Dispatcher.UIThread.InvokeAsync(async () => Console.WriteLine("exts " + await _web!.Exts())); break;
                    case "ext": _ = Dispatcher.UIThread.InvokeAsync(async () => { try { var d = Extensions.All.First(x => x.Id == a[1]); await Extensions.Get(d); S.WebExtensions.Add(d.Id); Console.WriteLine("ext " + d.Id + " " + (await SyncWeb() ?? "ok")); } catch (Exception e) { Console.WriteLine("ext " + a[1] + " " + e.Message); } }); break;
                    case "snap": _ = Dispatcher.UIThread.InvokeAsync(async () => { try { await _web!.Snap(a[1]); Console.WriteLine("snapped"); } catch (Exception e) { Console.WriteLine(e.Message); } }); break;
                    case "queue": QueueWeb(a[1], a[2]); break;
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
                    case "drop": ((Avalonia.Controls.Button)typeof(MainWindow).GetField(a[1], System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.GetValue(this)!).Flyout!.ShowAt(this); break;
                    case "dropshot": { var fl = (Avalonia.Controls.Flyout)((Avalonia.Controls.Button)typeof(MainWindow).GetField(a[1], System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.GetValue(this)!).Flyout!; var fc = (Avalonia.Controls.Control)fl.Content!; var bm = new Avalonia.Media.Imaging.RenderTargetBitmap(new Avalonia.PixelSize(300, 440)); bm.Render(fc); bm.Save(a[2], new Avalonia.Media.Imaging.PngBitmapEncoderOptions()); break; }
                    case "miss": lock (L.Missing) { o.AddRange(L.Missing.Order()); L.Missing.Clear(); } break;
                    case "lang": S.Language = a[1]; Save(); SetLanguage(); break;
                    case "tr": o.Add(L.T(a[1].Replace("\\n", "\n"))); break;
                    case "pin": o.Add(_remote?.Pin ?? ""); break;
                }
            }
            catch (Exception e) { o.Add("ERR " + x + " " + e); }
            File.WriteAllLines(Path.Combine(Settings.Dir, "out.txt"), o); return true;
        }, TimeSpan.FromMilliseconds(80));
    }
}
#endif
