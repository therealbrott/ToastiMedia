using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace ToastiMedia;

/// <summary>Everything played before, files and web pages together.</summary>
public sealed class HistoryPanel : UserControl
{
    readonly MainWindow _w; readonly StackPanel _list = new() { Spacing = 1 }; readonly TextBox _find = new() { PlaceholderText = "Search history", Width = 300, HorizontalAlignment = HorizontalAlignment.Left };

    public HistoryPanel(MainWindow w)
    {
        _w = w; _find.TextChanged += (_, _) => Fill();
        var close = Ui.Icon(Icons.Close, "Close history", w.CloseSheet, 14); close.HorizontalAlignment = HorizontalAlignment.Right; close.VerticalAlignment = VerticalAlignment.Top; close.Margin = new(8);
        bool sure = false; Button all = null!; all = Ui.Btn("Clear history", () => { if (!sure) { sure = true; all.Content = "Click again to clear"; return; } sure = false; all.Content = "Clear history"; History.Clear(); Fill(); });
        var page = Ui.Stack(12, Ui.Text("History", "h1"), Ui.Line(8, _find, all), _list); page.Margin = new(26, 20, 26, 30);
        Content = new Grid { Children = { new ScrollViewer { Content = page }, close } }; AttachedToVisualTree += (_, _) => Fill();
    }

    void Fill()
    {
        _list.Children.Clear(); var q = _find.Text?.Trim() ?? ""; string day = "";
        foreach (var h in History.Items.Where(h => h.Title.Contains(q, StringComparison.OrdinalIgnoreCase)).ToList())
        {
            var d = h.When.ToLocalTime().Date; var n = d == DateTime.Today ? "Today" : d == DateTime.Today.AddDays(-1) ? "Yesterday" : d.ToString("d MMMM yyyy");
            if (n != day) { day = n; var t = Ui.Text(n, "h2"); t.FontSize = 14; t.Margin = new(0, 12, 0, 4); _list.Children.Add(t); }
            var m = Media.Item(h.Path, h.Title); var at = History.ResumeAt(h.Path);
            var row = Ui.Row("", false, () => { _w.CloseSheet(); _w.PlayFrom(h); });
            var info = Ui.Text((at > 0 ? Ui.Time(at) + " of " : "") + Ui.Time(h.Dur), "hint", "num"); info.Margin = new(16, 0, 0, 0);
            row.Content = new Grid { ColumnDefinitions = new("*,Auto"), Children = { Ui.Stack(1, new TextBlock { Text = h.Title, TextTrimming = TextTrimming.CharacterEllipsis }.Own(), Ui.Text(m.Folder, "hint").Own()), info.At(1) } }; row.HorizontalContentAlignment = HorizontalAlignment.Stretch;
            var del = Ui.Icon(Icons.Close, "Remove from history", () => { History.Remove(h.Path); Fill(); }, 11);
            _list.Children.Add(new Grid { ColumnDefinitions = new("*,Auto"), Children = { row, del.At(1) } });
        }
        if (_list.Children.Count == 0) _list.Children.Add(Ui.Text(History.Items.Count == 0 ? "Nothing here yet." : "Nothing matches.", "muted"));
    }
}
