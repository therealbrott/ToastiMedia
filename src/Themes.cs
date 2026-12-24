using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Styling;

namespace ToastiMedia;

public sealed record ThemeDef(string Name, string Bg, string Surface, string Text, string Accent);

public static class Themes
{
    public static readonly ThemeDef[] All =
    [
        new("Burnt toast", "#15110E", "#211B16", "#F4EBDD", "#F0B44C"),
        new("Butter",      "#F6EEDC", "#FFFAEE", "#2E2417", "#B96A16"),
        new("Strawberry jam", "#170D18", "#261728", "#FBE9F1", "#F2668B"),
        new("Matcha",      "#10150F", "#1A2218", "#E9F0E0", "#9CC65A"),
        new("Blueberry",   "#0E131C", "#17202E", "#E4ECF7", "#6AA5F2"),
        new("Lights out",  "#000000", "#0D0D0D", "#EDEDED", "#E8E8E8"),
        new("Paper",       "#ECEEF0", "#FFFFFF", "#1B1F24", "#1F6F5C"),
        new("Marmalade",   "#1A120B", "#2B1C0F", "#FFEBD6", "#FF7A2F"),
        new("Terminal",    "#080B08", "#101610", "#C9F2C7", "#46D160"),
        new("Cinema",      "#120B0B", "#1D1212", "#F2E6DA", "#C9302C"),
    ];

    public static event Action? Changed;
    public static ThemeDef Current { get; private set; } = All[0];

    public static ThemeDef Resolve(Settings s)
    {
        var t = All.FirstOrDefault(x => x.Name == s.Theme) ?? All[0];
        return new(t.Name, Ok(s.CustomBg) ?? t.Bg, Ok(s.CustomSurface) ?? t.Surface, Ok(s.CustomText) ?? t.Text, Ok(s.CustomAccent) ?? t.Accent);
    }

    static string? Ok(string? c) => c != null && Color.TryParse(c, out _) ? c : null;

    public static double Luma(Color c)
    {
        static double L(byte b) { double v = b / 255.0; return v <= .03928 ? v / 12.92 : Math.Pow((v + .055) / 1.055, 2.4); }
        return .2126 * L(c.R) + .7152 * L(c.G) + .0722 * L(c.B);
    }

    public static Color Mix(Color a, Color b, double t) => Color.FromRgb(
        (byte)(a.R + (b.R - a.R) * t), (byte)(a.G + (b.G - a.G) * t), (byte)(a.B + (b.B - a.B) * t));

    public static readonly Color Dough = Color.Parse("#F3E3C2");
    /// <summary>The Bread bar style is on, so bars bake from dough to crust instead of heating up.</summary>
    public static bool Bread { get; private set; }

    /// <summary>A toaster warming up, from ember to white hot. Themes with another accent heat up in their own colour, and light themes stop at orange so the hot end stays visible.</summary>
    public static (double At, Color C)[] HeatStops(ThemeDef t)
    {
        if (Bread) return [(0, Dough), (.35, Color.Parse("#E3B46C")), (.7, Color.Parse("#C98338")), (1, Color.Parse("#A65B1F"))];
        var ac = Color.Parse(t.Accent); var h = ac.ToHsl(); bool dark = Luma(Color.Parse(t.Bg)) < .35;
        if (h.H is >= 8 and <= 65 && h.S > .4)
            return dark ? [(0, Color.Parse("#B42A10")), (.4, Color.Parse("#F0561D")), (.75, h.H > 30 ? ac : Color.Parse("#F9A03F")), (1, Color.Parse("#FFE7A3"))] : [(0, Color.Parse("#8E240E")), (.5, Color.Parse("#C9450C")), (1, Color.Parse("#EF8A1B"))];
        return [(0, Mix(ac, Colors.Black, .45)), (.6, ac), (1, dark ? Mix(ac, Colors.White, .55) : Mix(ac, Colors.White, .2))];
    }

    /// <summary>The heat spread over a bar of this width, so a fuller bar reaches a hotter colour.</summary>
    public static IBrush HeatBrush(double width)
    {
        var b = new LinearGradientBrush { StartPoint = new(0, 0, RelativeUnit.Absolute), EndPoint = new(Math.Max(1, width), 0, RelativeUnit.Absolute) };
        foreach (var (at, c) in HeatStops(Current)) b.GradientStops.Add(new(c, at)); return b.ToImmutable();
    }

    /// <summary>How toasted a slice is, from dough to charcoal.</summary>
    public static readonly (double At, Color C)[] ToastStops = [(0, Color.Parse("#FBEFD5")), (.3, Color.Parse("#EFCB8E")), (.6, Color.Parse("#CB8439")), (.85, Color.Parse("#7A4219")), (1, Color.Parse("#1E1512"))];
    public static Color ToastAt(double x) => At(ToastStops, x);
    public static Color HeatAt(double x) => At(HeatStops(Current), x);
    static Color At((double At, Color C)[] s, double x)
    {
        for (int i = 1; i < s.Length; i++) if (x <= s[i].At) return Mix(s[i - 1].C, s[i].C, Math.Clamp((x - s[i - 1].At) / (s[i].At - s[i - 1].At), 0, 1)); return s[^1].C;
    }

    static Color Alpha(Color c, double a) => Color.FromArgb((byte)(Math.Clamp(a, 0, 1) * 255), c.R, c.G, c.B);

    public static void Apply(Settings s)
    {
        var app = Application.Current!;
        var t = Current = Resolve(s); Bread = s.SeekStyle == "bread";
        Color bg = Color.Parse(t.Bg), sf = Color.Parse(t.Surface), tx = Color.Parse(t.Text), ac = Color.Parse(t.Accent);
        bool dark = Luma(bg) < 0.35;
        app.RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light;
        var r = app.Resources;
        void B(string k, Color c) => r[k] = new SolidColorBrush(c);
        B("TBg", bg);
        B("TPanel", Alpha(sf, s.PanelOpacity));
        B("TSurface", sf);
        B("TRaise", Mix(sf, tx, .08));
        B("TRaise2", Mix(sf, tx, .15));
        B("TLine", Alpha(tx, .13));
        B("TText", tx);
        B("TMuted", Mix(tx, sf, .34));
        B("TAccent", ac);
        B("TAccentSoft", Alpha(ac, .18));
        B("TOnAccent", Luma(ac) > .32 ? Color.Parse("#17120C") : Colors.White);
        // The bar and title sit on video, so they get a scrim in the theme's own background colour.
        r["TScrimUp"] = Scrim(bg, 1); r["TScrimDown"] = Scrim(bg, 0);
        r["TRadius"] = new CornerRadius(s.Radius);
        r["TRadiusS"] = new CornerRadius(Math.Round(s.Radius * .6));
        r["TRadiusL"] = new CornerRadius(Math.Round(s.Radius * 1.5));
        r["TFont"] = new FontFamily(string.IsNullOrWhiteSpace(s.Font) ? "Segoe UI Variable Text, Segoe UI" : s.Font + ", Segoe UI");
        r["SystemAccentColor"] = ac;
        foreach (var (k, m) in new[] { ("Dark1", .12), ("Dark2", .24), ("Dark3", .36) }) r["SystemAccentColor" + k] = Mix(ac, Colors.Black, m);
        foreach (var (k, m) in new[] { ("Light1", .12), ("Light2", .24), ("Light3", .36) }) r["SystemAccentColor" + k] = Mix(ac, Colors.White, m);
        Changed?.Invoke();
    }

    static LinearGradientBrush Scrim(Color bg, int strongAt) => new()
    {
        StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative), EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative),
        GradientStops = { new(Alpha(bg, strongAt == 0 ? .88 : 0), 0), new(Alpha(bg, strongAt == 1 ? .86 : .45), strongAt == 1 ? .38 : .5), new(Alpha(bg, strongAt == 1 ? .97 : 0), 1) }
    };

    sealed record Shared(string Bg, string Surface, string Text, string Accent, double Radius, string BarLayout, string SeekStyle);

    public static string Export(Settings s)
    {
        var t = Resolve(s);
        return JsonSerializer.Serialize(new Shared(t.Bg, t.Surface, t.Text, t.Accent, s.Radius, s.BarLayout, s.SeekStyle), new JsonSerializerOptions { WriteIndented = true });
    }

    public static bool Import(Settings s, string json)
    {
        try
        {
            var t = JsonSerializer.Deserialize<Shared>(json);
            if (t == null || Ok(t.Bg) == null || Ok(t.Surface) == null || Ok(t.Text) == null || Ok(t.Accent) == null) return false;
            (s.CustomBg, s.CustomSurface, s.CustomText, s.CustomAccent) = (t.Bg, t.Surface, t.Text, t.Accent);
            s.Radius = Math.Clamp(t.Radius, 0, 24);
            if (t.BarLayout is "docked" or "floating") s.BarLayout = t.BarLayout;
            if (t.SeekStyle is "line" or "thick" or "wave" or "bread") s.SeekStyle = t.SeekStyle;
            return true;
        }
        catch { return false; }
    }
}
