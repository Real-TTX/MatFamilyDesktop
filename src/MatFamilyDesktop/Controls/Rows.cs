using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using MatDesktop;
using MatFamilyDesktop.Core.Models;

namespace MatFamilyDesktop.Controls;

/// <summary>The lines the pages share: events, entries of a list.</summary>
internal static class Rows
{
    /// <summary>The colour of an event: of who takes part first, else of the circle.</summary>
    public static string ColourOf(Occurrence item, Circle circle) => item.Members.Select(id => circle.Find(id)?.Color).FirstOrDefault(colour => colour is not null) ?? circle.Color;

    /// <summary>A line one can press, over the whole width; null as the action makes it a plain one.</summary>
    public static Control Press(Control content, string name, Action? open)
    {
        if (open is null) return new Border { Child = content, Padding = new Thickness(10, 7) };
        var button = new Button { Content = content, Padding = new Thickness(10, 7), MinHeight = 0, FontWeight = FontWeight.Normal, HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Stretch }.Themed("MatButton.Ghost").Named(name);
        button.Click += (_, _) => open();
        return button;
    }

    /// <summary>An event: its colour, its title, when and where, who takes part.</summary>
    /// <param name="showsDay">The day before the time, in lists of several days.</param>
    public static Control Event(Occurrence item, DateOnly day, Circle circle, Action<Occurrence> open, bool showsDay = false)
    {
        List<string> details = [];
        if (showsDay) details.Add(Words.Day(item.Start));
        if (item.IsBirthday) details.Add(T("Geburtstag", "Birthday"));
        else if (!showsDay || item.StartTime is not null) details.Add(Words.TimeOf(item, showsDay ? item.Start : day));
        if (item.Location is { Length: > 0 } place) details.Add(place);
        var members = item.Members.Select(id => circle.Find(id)).OfType<Member>().ToList();
        var bar = new Border { Width = 4, CornerRadius = new CornerRadius(2), Background = Ui.Colour(ColourOf(item, circle)), VerticalAlignment = VerticalAlignment.Stretch };
        var title = Ui.Text(item.Title, wraps: false);
        title.FontWeight = FontWeight.Medium;
        title.Use(TextBlock.ForegroundProperty, "Mat.Text");
        var text = new StackPanel { Margin = new Thickness(12, 0), Spacing = 1, VerticalAlignment = VerticalAlignment.Center, Children = { title, Ui.Text(string.Join(" · ", details), "MatText.Muted", wraps: false) } };
        var end = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, VerticalAlignment = VerticalAlignment.Center };
        if (item.IsPrivate) end.Children.Add(Ui.Glyph("lock", size: 15));
        if (item.IsBirthday) end.Children.Add(Ui.Glyph("gift", "Mat.AccentText", 18));
        else if (members.Count > 0) end.Children.Add(People.Rounds(members));
        var row = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"), Children = { bar, text.Cell(0, 1), end.Cell(0, 2) } };
        return Press(row, $"{item.Title}, {string.Join(", ", details)}", item.IsBirthday ? null : () => open(item));
    }

    /// <summary>An entry of a list: checked off at its round, opened everywhere else.</summary>
    /// <param name="check">null for whoever only looks.</param>
    public static Control Item(ListItem item, Circle circle, Action<bool>? check, Action? open, bool showsList = false)
    {
        var isLate = !item.Done && item.Due < Words.Today;
        List<string> details = [];
        if (item.Quantity is { Length: > 0 } quantity) details.Add(quantity);
        if (item.Due is { } due) details.Add(Words.Day(due) + (item.DueTime is { } at ? ", " + Words.Time(at) : ""));
        if (item.RuleText is { Length: > 0 } rule) details.Add(rule);
        if (item.Notes is { Length: > 0 } notes) details.Add(notes.ReplaceLineEndings(" "));
        var title = Ui.Text(item.Text, wraps: false).Use(TextBlock.ForegroundProperty, item.Done ? "Mat.TextFaint" : "Mat.Text");
        title.FontWeight = FontWeight.Medium;
        if (item.Done) title.TextDecorations = TextDecorations.Strikethrough;
        var text = new StackPanel { Spacing = 1, VerticalAlignment = VerticalAlignment.Center, Children = { title } };
        if (details.Count > 0) text.Children.Add(Ui.Text(string.Join(" · ", details), "MatText.Muted", wraps: false).Use(TextBlock.ForegroundProperty, isLate ? "Mat.DangerText" : "Mat.TextMuted"));
        var row = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), MinHeight = 24, Children = { text } };
        if (circle.Find(item.Assignee) is { } who) row.Children.Add(People.Round(who, 26).Cell(0, 1));
        var press = Press(row, item.Text, open);
        var round = new CheckRound(item.Done, item.Text, check);
        return new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), Children = { round, press.Cell(0, 1) } };
    }

    /// <summary>A card with a heading, lines and, at the right of the heading, a way to the rest.</summary>
    public static Border Card(string icon, string title, IEnumerable<Control> lines, Control? action = null)
    {
        var heading = Ui.Text(title, "MatText.SectionTitle", wraps: false);
        heading.VerticalAlignment = VerticalAlignment.Center;
        Avalonia.Automation.AutomationProperties.SetHeadingLevel(heading, 2);
        var head = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"), Margin = new Thickness(10, 2, 4, 6), MinHeight = 30, Children = { Ui.Glyph(icon, "Mat.AccentText", 18), heading.Cell(0, 1) } };
        heading.Margin = new Thickness(10, 0);
        if (action is not null) head.Children.Add(action.Cell(0, 2));
        var column = new StackPanel { Children = { head } };
        column.Children.AddRange(lines);
        return Ui.Card(column, 10);
    }

    /// <summary>A quiet line in a card without entries.</summary>
    public static Control Nothing(string words)
    {
        var text = Ui.Text(words, "MatText.Muted");
        text.Margin = new Thickness(10, 6);
        return text;
    }
}

/// <summary>The round in front of an entry: a click checks it off or puts it back.</summary>
internal sealed class CheckRound : Button
{
    public CheckRound(bool isDone, string name, Action<bool>? check)
    {
        this.Themed("MatButton.Icon");
        (VerticalAlignment, IsEnabled) = (VerticalAlignment.Center, check is not null);
        var tick = new MatIcon { Icon = "check", Size = 13, StrokeWidth = 3.4, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, IsVisible = isDone }.Use(MatIcon.ForegroundProperty, "Mat.Surface");
        var round = new Border { Width = 22, Height = 22, CornerRadius = new CornerRadius(11), BorderThickness = new Thickness(2), Child = tick }.Use(Border.BorderBrushProperty, isDone ? "Mat.Success" : "Mat.BorderStrong");
        if (isDone) round.Use(Border.BackgroundProperty, "Mat.Success");
        Content = round;
        this.Named(isDone ? F("„{0}“ wieder öffnen", "Put “{0}” back", name) : F("„{0}“ abhaken", "Check off “{0}”", name));
        PointerEntered += (_, _) => { if (!isDone) round.Use(Border.BorderBrushProperty, "Mat.Success"); };
        PointerExited += (_, _) => { if (!isDone) round.Use(Border.BorderBrushProperty, "Mat.BorderStrong"); };
        Click += (_, _) =>
        {
            // Seen at once; the answer of the server draws the list anew.
            tick.IsVisible = !isDone;
            if (!isDone) round.Use(Border.BackgroundProperty, "Mat.Success");
            else round.Background = Brushes.Transparent;
            check?.Invoke(!isDone);
        };
    }

    protected override Type StyleKeyOverride => typeof(Button);
}
