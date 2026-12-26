using System.IO.Pipes;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;

namespace ToastiMedia;

static class Program
{
    static string PipeName => "ToastiMedia-" + Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(Environment.UserName + Settings.Dir)))[..16];
    public static Settings S = null!;
    public static string[] Args = [];
    /// <summary>The version the update pop-up last restarted for. It never restarts twice for the same one.</summary>
    public static string Popped = "";
    public static bool StartHidden, StartMin, StartQuiet;

    [STAThread]
    static int Main(string[] args)
    {
        if (args is ["--forget"]) { Installed.Forget(); return 0; }
        StartHidden = args.Contains("--tray"); StartMin = args.Contains("--min"); StartQuiet = args.Contains("--quiet"); Popped = args.LastOrDefault(a => a.StartsWith("--popped="))?[9..] ?? "";
        Args = args.Where(a => !a.StartsWith("--")).ToArray();
        // Windows can't load DLLs from very long paths, which would otherwise look like the app silently failing to open.
        if (AppContext.BaseDirectory.Length > 200) { MessageBoxW(0, "ToastiMedia is in a folder with a very long path, so Windows can't load it. Move the ToastiMedia folder somewhere shorter, such as Documents, and open it again.", "ToastiMedia", 0x30); return 1; }
        S = Settings.Load(); if (Updater.AtStart(args, S.Updates != "off")) return 0;
        return Start(args);
    }

    /// <summary>Separate from Main so the interface libraries aren't loaded while an update may still replace them.</summary>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    static int Start(string[] args)
    {
        using var one = new Mutex(true, PipeName, out bool first);
        if (!first && S.SingleInstance && Forward(Args)) return 0;
        Installed.NoteVersion();
        AppDomain.CurrentDomain.UnhandledException += (_, e) => { try { File.AppendAllText(Path.Combine(Settings.Dir, "crash.log"), $"{DateTime.Now:u} {e.ExceptionObject}\n"); } catch { } };
        return Build().StartWithClassicDesktopLifetime(args);
    }

    public static AppBuilder Build() => AppBuilder.Configure<App>().UseWin32().UseSkia().UseHarfBuzz().With(new Win32PlatformOptions
    {
        RenderingMode = S.Renderer switch { "wgl" => [Win32RenderingMode.Wgl, Win32RenderingMode.AngleEgl], _ => [Win32RenderingMode.AngleEgl, Win32RenderingMode.Wgl] }
    });

    [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)] static extern int MessageBoxW(nint h, string text, string title, uint type);

    static bool Forward(string[] files)
    {
        try
        {
            using var p = new NamedPipeClientStream(".", PipeName, PipeDirection.Out, PipeOptions.CurrentUserOnly);
            p.Connect(1500);
            using var w = new StreamWriter(p);
            foreach (var f in files) w.WriteLine(Media.IsUrl(f) ? f : Path.GetFullPath(f));
            return true;
        }
        catch { return false; }
    }

    public static async Task Listen(Action<string[]> open)
    {
        while (true)
        {
            try
            {
                using var p = new NamedPipeServerStream(PipeName, PipeDirection.In, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                await p.WaitForConnectionAsync();
                using var r = new StreamReader(p);
                open((await r.ReadToEndAsync()).Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
            }
            catch { await Task.Delay(1000); }
        }
    }
}

public class App : Application
{
    public override void Initialize() => AvaloniaXamlLoader.Load(this);
    public override void OnFrameworkInitializationCompleted()
    {
        L.Use(Program.S.Language); Themes.Apply(Program.S);
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime d) { d.ShutdownMode = ShutdownMode.OnMainWindowClose; d.MainWindow = new MainWindow(Program.S); }
        base.OnFrameworkInitializationCompleted();
    }
}
