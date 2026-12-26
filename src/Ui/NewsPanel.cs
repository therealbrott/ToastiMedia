using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace ToastiMedia;

/// <summary>Patch notes. They come from CHANGELOG.md, which is built into the app, so they work offline.</summary>
public sealed class NewsPanel : UserControl
{
    public NewsPanel(MainWindow w)
    {
        var close = Ui.Icon(Icons.Close, "Close", w.CloseSheet, 14); close.HorizontalAlignment = HorizontalAlignment.Right; close.VerticalAlignment = VerticalAlignment.Top; close.Margin = new(8);
        var page = Ui.Stack(6, Ui.Text("What's new", "h1"), Render(Log())); page.Margin = new(26, 20, 26, 30); page.MaxWidth = 720; page.HorizontalAlignment = HorizontalAlignment.Left;
        Content = new Grid { Children = { new ScrollViewer { Content = page }, close } };
    }

    static string Log() { using var s = typeof(NewsPanel).Assembly.GetManifestResourceStream("changelog.md")!; using var r = new StreamReader(s); return r.ReadToEnd(); }

    /// <summary>Shows the few marks the notes use: "## version", "**heading**" and "- point". Anything else is plain text.</summary>
    public static StackPanel Render(string notes)
    {
        var o = new StackPanel { Spacing = 5, FlowDirection = Avalonia.Media.FlowDirection.LeftToRight };
        foreach (var raw in notes.Split('\n'))
        {
            var l = raw.Trim(); if (l == "") continue;
            if (l.StartsWith("## ")) { var t = Ui.Text("Version " + l[3..], "h2"); t.Margin = new(0, 16, 0, 2); o.Children.Add(t); }
            else if (l.Length > 4 && l.StartsWith("**") && l.EndsWith("**")) o.Children.Add(new TextBlock { Text = l[2..^2], FontWeight = FontWeight.SemiBold, Margin = new(0, 6, 0, 0) }.Own());
            else if (l.StartsWith("- ")) o.Children.Add(new Grid { ColumnDefinitions = new("16,*"), Children = { new TextBlock { Text = "•" }, new TextBlock { Text = l[2..], TextWrapping = TextWrapping.Wrap }.Own().At(1) } });
            else o.Children.Add(new TextBlock { Text = l, TextWrapping = TextWrapping.Wrap }.Own());
        }
        return o;
    }
}
