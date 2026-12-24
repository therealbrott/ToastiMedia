#if TESTHOOK
using Avalonia.Threading;
namespace ToastiMedia;
/// <summary>Test builds only: runs lines dropped into a file, so checks never have to take over the mouse or keyboard.</summary>
public sealed partial class MainWindow
{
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
                    case "pin": o.Add(_remote?.Pin ?? ""); break;
                }
            }
            catch (Exception e) { o.Add("ERR " + x + " " + e); }
            File.WriteAllLines(Path.Combine(Settings.Dir, "out.txt"), o); return true;
        }, TimeSpan.FromMilliseconds(80));
    }
}
#endif
