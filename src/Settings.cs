using System.Text.Json;

namespace ToastiMedia;

/// <summary>Everything the user can change. Plain properties so the JSON file stays readable and hand-editable.</summary>
public sealed class Settings
{
    // Playback
    public bool Resume { get; set; } = true;
    public bool AutoNext { get; set; } = true;
    public string Loop { get; set; } = "off";            // off | one | all
    public bool Shuffle { get; set; }
    public double Speed { get; set; } = 1;
    public bool RememberSpeed { get; set; }
    public bool PitchCorrection { get; set; } = true;
    public double SkipShort { get; set; } = 5;
    public double SkipLong { get; set; } = 30;
    public bool PreciseSeek { get; set; }
    public bool LoadSiblings { get; set; }
    public bool PauseOnMinimize { get; set; }
    public bool KeepAwake { get; set; } = true;
    public bool StartFullscreen { get; set; }
    public bool RememberHistory { get; set; } = true;
    public string EndAction { get; set; } = "nothing";   // nothing | close

    // Video
    public string Quality { get; set; } = "potato";      // auto | potato | balanced | high
    public string Hwdec { get; set; } = "auto";          // auto | auto-copy | no
    public string Renderer { get; set; } = "angle";      // angle | wgl | software (restart)
    public string Aspect { get; set; } = "auto";
    public string Fit { get; set; } = "fit";             // fit | crop | stretch
    public int Rotate { get; set; }
    public double Zoom { get; set; }
    public double Brightness { get; set; }
    public double Contrast { get; set; }
    public double Saturation { get; set; }
    public double Gamma { get; set; }
    public double Hue { get; set; }
    public string Deinterlace { get; set; } = "auto";
    public bool Deband { get; set; }
    public string ToneMap { get; set; } = "auto";
    public string ShotFormat { get; set; } = "png";
    public string ShotFolder { get; set; } = "";
    public bool ShotSubs { get; set; } = true;

    // Audio
    public double Volume { get; set; } = 80;
    public bool Mute { get; set; }
    public double VolumeMax { get; set; } = 150;
    public string AudioDevice { get; set; } = "auto";
    public string Channels { get; set; } = "auto-safe";
    public bool Normalize { get; set; }
    public double AudioDelay { get; set; }
    public string AudioLang { get; set; } = "";
    public bool EqOn { get; set; }
    public double[] Eq { get; set; } = new double[10];

    // Subtitles
    public bool SubsOn { get; set; } = true;
    public bool SubAutoLoad { get; set; } = true;
    public string SubLang { get; set; } = "en";
    public string SubFont { get; set; } = "Segoe UI";
    public double SubSize { get; set; } = 42;
    public string SubColor { get; set; } = "#FFFFFF";
    public string SubOutline { get; set; } = "#000000";
    public double SubOutlineSize { get; set; } = 2.5;
    public double SubShadow { get; set; }
    public double SubBox { get; set; }
    public bool SubBold { get; set; }
    public double SubPos { get; set; } = 96;
    public double SubDelay { get; set; }
    public bool SubOverride { get; set; }
    public bool SubLift { get; set; } = true;

    // Look
    public string Language { get; set; } = "en";         // en | ar
    public string Theme { get; set; } = "Burnt toast";
    public bool MatchWindows { get; set; }
    public string LightTheme { get; set; } = "Butter";
    public string DarkTheme { get; set; } = "Burnt toast";
    public string? CustomAccent { get; set; }
    public string? CustomBg { get; set; }
    public string? CustomSurface { get; set; }
    public string? CustomText { get; set; }
    public double Radius { get; set; } = 10;
    public double UiScale { get; set; } = 1;
    public double PanelOpacity { get; set; } = 1;
    public string Font { get; set; } = "";
    public string BarLayout { get; set; } = "docked";    // docked | floating
    public bool Heat { get; set; } = true;              // seek and volume bars glow like a toaster
    public string SeekStyle { get; set; } = "bread";     // line | thick | wave | bread
    public bool Animations { get; set; }
    public double AnimSpeed { get; set; } = 1;
    public double HideDelay { get; set; } = 2.5;
    public bool ShowRemaining { get; set; }
    public bool Thumbnails { get; set; }
    public bool ToastMessages { get; set; } = true;
    public string ToastSide { get; set; } = "bottom";
    public bool ShowSkip { get; set; } = true;
    public bool ShowSpeed { get; set; } = true;
    public bool ShowShot { get; set; } = true;
    public bool OnTop { get; set; }

    // Input
    public string Wheel { get; set; } = "volume";        // volume | seek | off
    public string WheelCtrl { get; set; } = "speed";
    public string WheelShift { get; set; } = "seek";
    public bool WheelInvert { get; set; }
    public string Click { get; set; } = "pause";         // pause | off
    public string DoubleClick { get; set; } = "fullscreen";
    public string MiddleClick { get; set; } = "mute";
    public string RightClick { get; set; } = "off";
    public string SideBack { get; set; } = "previous";
    public string SideForward { get; set; } = "next";
    public bool DragWindow { get; set; } = true;
    public bool SingleInstance { get; set; } = true;
    public Dictionary<string, string> Keys { get; set; } = new();
    /// <summary>Shortcuts that also work while another app is in front.</summary>
    public Dictionary<string, string> Hotkeys { get; set; } = new();
    /// <summary>The volume handle is a slice of bread. Null goes along with the bread seek bar.</summary>
    public bool? VolumeBread { get; set; }
    public bool HotkeysOn { get; set; } = true;

    // Phone remote
    public bool Remote { get; set; }
    public int RemotePort { get; set; } = 8321;
    public string RemoteToken { get; set; } = "";
    public string RemoteName { get; set; } = "ToastiMedia";

    // Addons
    public List<string> Addons { get; set; } = new();

    // Downloads
    public string TorrentFolder { get; set; } = "";
    public bool TorrentShare { get; set; }
    public double TorrentUp { get; set; } = 100;         // KB/s
    public double TorrentDown { get; set; }              // KB/s, 0 is unlimited
    public bool TorrentPorts { get; set; }

    // Experimental
    public bool Captions { get; set; }
    public string CaptionModel { get; set; } = "base";
    public string CaptionLang { get; set; } = "auto";
    public bool CaptionTranslate { get; set; }
    public bool CaptionGpu { get; set; } = true;
    public int CaptionThreads { get; set; } = Math.Clamp(Environment.ProcessorCount / 4, 1, 6);
    public string Visualizer { get; set; } = "off";
    public bool Interpolation { get; set; }

    // Window
    public double WinW { get; set; } = 1120;
    public double WinH { get; set; } = 680;
    public bool RememberPlace { get; set; } = true;
    public int? WinX { get; set; }
    public int? WinY { get; set; }
    public bool WinMax { get; set; }
    public bool TrayIcon { get; set; }
    public bool MinToTray { get; set; }
    public bool CloseToTray { get; set; }
    public bool KeepQueue { get; set; } = true;
    public bool KeepLast { get; set; } = true;
    public bool MediaKeys { get; set; } = true;
    public bool MediaPicture { get; set; } = true;
    /// <summary>The bread bar was offered. Until then, the style to go back to.</summary>
    public bool BreadAsked { get; set; }
    public string? BeforeBread { get; set; }

    // Browser
    public bool WebLast { get; set; } = true;
    public bool WebHistory { get; set; } = true;
    public List<string> WebExtensions { get; set; } = new();
    public List<string> WebOwnExtensions { get; set; } = new();
    public Dictionary<string, string> WebExtensionIds { get; set; } = new();

    // Updates
    public string Updates { get; set; } = "auto";        // auto | ask | off
    public bool UpdatePopup { get; set; }
    /// <summary>The version the user already said "not now" to.</summary>
    public string UpdateTold { get; set; } = "";
    public bool ShowNews { get; set; } = true;
    public string LastVersion { get; set; } = "";

    static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    /// <summary>A file called "portable" next to the exe keeps all data beside the app instead of in AppData.</summary>
    public static readonly string Dir = Environment.GetEnvironmentVariable("TOASTIMEDIA_DATA") ??
        (File.Exists(Path.Combine(AppContext.BaseDirectory, "portable"))
            ? Path.Combine(AppContext.BaseDirectory, "data")
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ToastiMedia"));

    static string FilePath => Path.Combine(Dir, "settings.json");
    public static bool FirstRun { get; private set; }

    public static Settings Load()
    {
        Directory.CreateDirectory(Dir);
        try { if (File.Exists(FilePath)) return Read(File.ReadAllText(FilePath)); }
        catch { try { File.Copy(FilePath, FilePath + ".broken", true); } catch { } }
        FirstRun = true;
        return new Settings();
    }

    public static Settings Read(string json)
    {
        var s = JsonSerializer.Deserialize<Settings>(json) ?? new();
        if (s.Eq is not { Length: 10 }) s.Eq = new double[10];
        s.Keys ??= new(); s.Hotkeys ??= new(); s.Addons ??= new(); s.WebExtensions ??= new(); s.WebOwnExtensions ??= new(); s.WebExtensionIds ??= new();
        return s;
    }

    public static bool IsWeakPc => Environment.ProcessorCount <= 4 ||
        GC.GetGCMemoryInfo().TotalAvailableMemoryBytes < 6_500_000_000;

    /// <summary>The easy-on-the-PC set, which is also what a new install starts with.</summary>
    [System.Text.Json.Serialization.JsonIgnore] public bool Light => Quality == "potato" && !Animations && !Thumbnails && !Interpolation && Visualizer == "off";
    public void MakeNormal() { Quality = "auto"; Animations = Thumbnails = true; }

    public void MakeLight()
    {
        Quality = "potato"; Animations = false; Thumbnails = false; Deband = false;
        Interpolation = false; Visualizer = "off"; PanelOpacity = 1;
    }

    public string ToJson() => JsonSerializer.Serialize(this, Json);
    public void Save() => WriteSafe(FilePath, ToJson());

    /// <summary>Writes beside the target then swaps, so a crash mid-write never leaves a half file.</summary>
    public static void WriteSafe(string path, string text)
    {
        try { File.WriteAllText(path + ".tmp", text); File.Move(path + ".tmp", path, true); } catch { }
    }
}

public sealed class HistoryEntry { public string Path { get; set; } = ""; public string Title { get; set; } = ""; public double Pos { get; set; } public double Dur { get; set; } public DateTime When { get; set; } }

public static class History
{
    static readonly string FilePath = Path.Combine(Settings.Dir, "history.json");
    public static List<HistoryEntry> Items { get; private set; } = Load();

    static List<HistoryEntry> Load()
    {
        try { return JsonSerializer.Deserialize<List<HistoryEntry>>(File.ReadAllText(FilePath)) ?? new(); } catch { return new(); }
    }

    public static double ResumeAt(string path)
    {
        var h = Items.FirstOrDefault(x => x.Path == path);
        return h != null && h.Pos > 10 && h.Dur > 60 && h.Pos < h.Dur * 0.95 ? h.Pos : 0;
    }

    public static void Note(string path, string title, double pos, double dur)
    {
        Items.RemoveAll(x => x.Path == path);
        Items.Insert(0, new() { Path = path, Title = title, Pos = pos, Dur = dur, When = DateTime.UtcNow });
        if (Items.Count > 300) Items.RemoveRange(300, Items.Count - 300);
        Settings.WriteSafe(FilePath, JsonSerializer.Serialize(Items));
    }

    public static void Remove(string path) { Items.RemoveAll(x => x.Path == path); Settings.WriteSafe(FilePath, JsonSerializer.Serialize(Items)); }
    public static void Clear() { Items.Clear(); try { File.Delete(FilePath); } catch { } }
}
