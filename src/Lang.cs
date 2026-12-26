using System.Text;
using System.Text.RegularExpressions;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.VisualTree;

namespace ToastiMedia;

/// <summary>
/// Shows the interface in another language. The code stays in English: every label ends up in a TextBlock, so the text is swapped there,
/// using Assets/ar.txt. Names that belong to the user, such as video titles, are marked with <see cref="Raw"/> and never touched.
/// </summary>
public static class L
{
    /// <summary>Text that is someone's own: titles, file names, addon names.</summary>
    public static readonly AttachedProperty<bool> Raw = AvaloniaProperty.RegisterAttached<TextBlock, bool>("Raw", typeof(L));
    static readonly AttachedProperty<string?> English = AvaloniaProperty.RegisterAttached<TextBlock, string?>("English", typeof(L));

    static Dictionary<string, string>? _words; static List<(Regex Find, string Start, string Put)>? _shapes; static readonly Dictionary<string, string> _seen = [];
    static bool _wired, _self;
    public static bool Arabic { get; private set; }
    public static FlowDirection Flow => Arabic ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
#if TESTHOOK
    public static readonly HashSet<string> Missing = [];
#endif

    /// <summary>For codes, addresses, numbers with units, pictures and frequency bands: these read left to right in every language.</summary>
    public static T Ltr<T>(this T c) where T : Control { c.FlowDirection = FlowDirection.LeftToRight; return c; }

    /// <summary>Marks a label as someone's own words, so it is shown exactly as written.</summary>
    public static TextBlock Own(this TextBlock t) { t.SetValue(Raw, true); if (t.GetValue(English) is { } en) { t.SetValue(English, null); Put(t, en); } return t; }

    public static void Use(string lang)
    {
        bool ar = lang == "ar"; if (ar && _words == null) Read();
        if (ar && !_wired)
        {
            // Nothing is hooked up until Arabic is first used, so English costs nothing.
            _wired = true;
            TextBlock.TextProperty.Changed.AddClassHandler<TextBlock>((t, _) => { if (_self) return; t.SetValue(English, null); Show(t); });
            Control.LoadedEvent.AddClassHandler<TextBlock>((t, _) => Show(t));
        }
        Arabic = ar;
    }

    /// <summary>Swaps everything already on screen after the language changes.</summary>
    public static void Refresh(Visual root) { foreach (var t in root.GetVisualDescendants().OfType<TextBlock>()) Show(t); }

    static void Show(TextBlock t)
    {
        var en = t.GetValue(English);
        if (!Arabic) { if (en != null) { Put(t, en); t.SetValue(English, null); } return; }
        if (en != null || t.GetValue(Raw) || t.Text is not { Length: > 1 } s) return;
        var ar = T(s); if (ReferenceEquals(ar, s) || ar == s) return;
        t.SetValue(English, s); Put(t, ar);
    }

    static void Put(TextBlock t, string s) { _self = true; try { t.SetCurrentValue(TextBlock.TextProperty, s); } finally { _self = false; } }

    public static string T(string s) => Arabic && s.Any(char.IsAsciiLetter) ? Find(s, 0) : s;

    static string Find(string s, int depth)
    {
        if (_words!.TryGetValue(s, out var w)) return w;
        if (depth > 0 && _words.TryGetValue(s + ".", out w)) return w.TrimEnd('.'); // a sentence quoted inside another one
        lock (_seen) if (_seen.TryGetValue(s, out w)) return w;
        string r = s;
        if (s.Contains('\n')) r = string.Join('\n', s.Split('\n').Select(x => Find(x, depth)));
        else if (depth < 3 && s.Length < 600)
            foreach (var (find, start, put) in _shapes!)
            {
                if (!s.StartsWith(start, StringComparison.Ordinal) || find.Match(s) is not { Success: true } m) continue;
                r = put; for (int i = 1; i < m.Groups.Count; i++) r = r.Replace("{" + (i - 1) + "}", Find(m.Groups[i].Value, depth + 1)); break;
            }
#if TESTHOOK
        if (r == s && depth == 0) lock (_seen) Missing.Add(s);
#endif
        lock (_seen) { if (_seen.Count > 2000) _seen.Clear(); _seen[s] = r; }
        return r;
    }

    // Each line is "English = Arabic". {0} stands for any text and {0#} for a number.
    static void Read()
    {
        _words = []; _shapes = [];
        using var r = new StreamReader(typeof(L).Assembly.GetManifestResourceStream("ar.txt")!, Encoding.UTF8);
        while (r.ReadLine() is { } l)
        {
            int at = l.IndexOf(" = ", StringComparison.Ordinal); if (at < 1 || l[0] == ';') continue; string en = l[..at], ar = l[(at + 3)..];
            if (!en.Contains("{0")) { _words[en] = ar; continue; }
            var p = Regex.Replace(Regex.Escape(en), @"\\\{\d(\\#)?}", m => m.Groups[1].Success ? @"([\d.,:%-]+)" : "(.+?)");
            _shapes.Add((new Regex("^" + p + "$", RegexOptions.CultureInvariant), en[..en.IndexOf('{')], ar));
        }
        // The most exact line wins: "Version 2 is ready" before "Version 2".
        _shapes = [.. _shapes.OrderByDescending(x => x.Start.Length).ThenByDescending(x => x.Find.ToString().Length)];
    }
}
