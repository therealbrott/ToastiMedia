using System.Diagnostics;
using Microsoft.Win32;

namespace ToastiMedia;

/// <summary>Offers ToastiMedia in Windows' "Open with" and Default apps, for this user only. Runs only when asked from Settings.</summary>
public static class FileTypes
{
    const string Prog = "ToastiMedia.Media", Root = @"Software\ToastiMedia";
    static IEnumerable<string> Exts => Media.Video.Concat(Media.Audio).Concat(Media.Lists).Where(e => e is not (".gif" or ".apng" or ".ts" or ".tta"));

    public static void Register()
    {
        var exe = Environment.ProcessPath!;
        using (var k = Registry.CurrentUser.CreateSubKey($@"Software\Classes\{Prog}")) { k.SetValue("", "Media file"); using var i = k.CreateSubKey("DefaultIcon"); i.SetValue("", $"\"{exe}\",0"); using var c = k.CreateSubKey(@"shell\open\command"); c.SetValue("", $"\"{exe}\" \"%1\""); }
        using (var k = Registry.CurrentUser.CreateSubKey(Root + @"\Capabilities")) { k.SetValue("ApplicationName", "ToastiMedia"); k.SetValue("ApplicationDescription", "Plays any video or music file"); using var f = k.CreateSubKey("FileAssociations"); foreach (var e in Exts) f.SetValue(e, Prog); }
        using (var k = Registry.CurrentUser.CreateSubKey(@"Software\RegisteredApplications")) k.SetValue("ToastiMedia", Root + @"\Capabilities");
        foreach (var e in Exts) using (var k = Registry.CurrentUser.CreateSubKey($@"Software\Classes\{e}\OpenWithProgids")) k.SetValue(Prog, "");
        try { Process.Start(new ProcessStartInfo("ms-settings:defaultapps?registeredAppUser=ToastiMedia") { UseShellExecute = true }); } catch { }
    }

    public static void Unregister()
    {
        foreach (var e in Exts) using (var k = Registry.CurrentUser.OpenSubKey($@"Software\Classes\{e}\OpenWithProgids", true)) k?.DeleteValue(Prog, false);
        using (var k = Registry.CurrentUser.OpenSubKey(@"Software\RegisteredApplications", true)) k?.DeleteValue("ToastiMedia", false);
        Registry.CurrentUser.DeleteSubKeyTree($@"Software\Classes\{Prog}", false); Registry.CurrentUser.DeleteSubKeyTree(Root, false);
    }
}

/// <summary>Opens ToastiMedia in the tray when the user signs in. Off unless they turn it on.</summary>
public static class Autostart
{
    const string Run = @"Software\Microsoft\Windows\CurrentVersion\Run";
    public static bool On
    {
        get { using var k = Registry.CurrentUser.OpenSubKey(Run); return k?.GetValue("ToastiMedia") is string; }
        set { using var k = Registry.CurrentUser.CreateSubKey(Run); if (value) k.SetValue("ToastiMedia", $"\"{Environment.ProcessPath}\" --tray"); else k.DeleteValue("ToastiMedia", false); }
    }
}

/// <summary>What the Setup file and Windows' list of installed apps need from the app. Does nothing for a copy that was only unzipped.</summary>
public static class Installed
{
    const string Key = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\ToastiMedia";

    /// <summary>The app updates itself, so keep the version Windows shows in step.</summary>
    public static void NoteVersion()
    {
        try
        {
            using var k = Registry.CurrentUser.OpenSubKey(Key, true); if (k?.GetValue("InstallLocation") is not string at || !Mine(Path.Combine(at, "ToastiMedia.exe"))) return;
            var v = Updater.Current.ToString(); if (k.GetValue("DisplayVersion") as string != v) k.SetValue("DisplayVersion", v);
        }
        catch { }
    }

    /// <summary>Called by the uninstaller. Leaves entries alone that belong to another copy.</summary>
    public static void Forget()
    {
        try { using var k = Registry.CurrentUser.OpenSubKey(@"Software\Classes\ToastiMedia.Media\shell\open\command"); if (Mine(k?.GetValue("") as string)) FileTypes.Unregister(); } catch { }
        try { using var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run"); if (Mine(k?.GetValue("ToastiMedia") as string)) Autostart.On = false; } catch { }
    }

    static bool Mine(string? command) => command?.TrimStart('"').StartsWith(Environment.ProcessPath!, StringComparison.OrdinalIgnoreCase) == true;
}
