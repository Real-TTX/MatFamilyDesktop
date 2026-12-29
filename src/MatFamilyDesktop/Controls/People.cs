using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using MatDesktop;
using MatFamilyDesktop.Core.Models;

namespace MatFamilyDesktop.Controls;

/// <summary>Members as coloured rounds with their initials.</summary>
internal static class People
{
    public static Border Round(string initials, string colour, double side = 32) => new()
    {
        Width = side, Height = side, CornerRadius = new CornerRadius(side / 2), Background = Ui.Colour(colour), VerticalAlignment = VerticalAlignment.Center,
        Child = new TextBlock { Text = initials, FontSize = Math.Round(side * 0.4), FontWeight = FontWeight.SemiBold, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }
    };

    public static Border Round(Member member, double side = 32)
    {
        var round = Round(member.Initials, member.Color, side).Named(member.Name);
        ToolTip.SetTip(round, member.Name);
        return round;
    }

    /// <summary>Who takes part, their rounds a little over one another.</summary>
    public static StackPanel Rounds(IReadOnlyList<Member> members, double side = 26)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = -side * 0.22, VerticalAlignment = VerticalAlignment.Center };
        foreach (var member in members.Take(4))
        {
            var round = Round(member, side);
            // A ring in the colour of the ground parts them.
            row.Children.Add(new Border { CornerRadius = new CornerRadius(side), BorderThickness = new Thickness(1.5), Child = round }.Use(Border.BorderBrushProperty, "Mat.Surface"));
        }
        if (members.Count > 4) row.Children.Add(new Border { Padding = new Thickness(side * 0.4, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, Child = Ui.Text("+" + (members.Count - 4), "MatText.Muted", wraps: false) });
        return row;
    }
}

/// <summary>Something that is on or off, in a frame of its own: a member, a day of the week, a favourite.</summary>
internal sealed class Chip : ToggleButton
{
    public Chip(string name, Control content, bool isOn)
    {
        this.Themed("MatRibbon.Toggle").Named(name);
        (Content, Padding, MinHeight, CornerRadius, HorizontalContentAlignment) = (content, new Thickness(12, 0), 34, new CornerRadius(17), HorizontalAlignment.Center);
        IsCheckedChanged += (_, _) => Show();
        IsChecked = isOn;
        Show();
    }

    protected override Type StyleKeyOverride => typeof(ToggleButton);
    public bool IsOn => IsChecked == true;
    private void Show() => this.Use(BorderBrushProperty, IsOn ? "Mat.Accent" : "Mat.BorderStrong");
}

/// <summary>Who an event is for: any number of members, nobody means everybody.</summary>
internal sealed class PeopleChoice : WrapPanel
{
    private readonly Dictionary<long, Chip> _buttons = [];

    public PeopleChoice(IReadOnlyList<Member> members, IEnumerable<long> chosen)
    {
        var now = chosen.ToHashSet();
        foreach (var member in members)
        {
            var words = new TextBlock { Text = member.Name, VerticalAlignment = VerticalAlignment.Center };
            var button = new Chip(member.Name, new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { People.Round(member.Initials, member.Color, 24), words } }, now.Contains(member.Id)) { Margin = new Thickness(0, 0, 8, 8), Padding = new Thickness(5, 0, 12, 0) };
            button.IsCheckedChanged += (_, _) => Changed?.Invoke();
            _buttons[member.Id] = button;
            Children.Add(button);
        }
        this.Named(T("Für wen?", "For whom?"));
    }

    public event Action? Changed;
    public IReadOnlyList<long> Chosen => [.. _buttons.Where(pair => pair.Value.IsOn).Select(pair => pair.Key)];
}

/// <summary>One colour of the palette.</summary>
internal sealed class ColourChoice : WrapPanel
{
    private readonly List<RadioButton> _dots = [];

    public ColourChoice(IReadOnlyList<string> colours, string? chosen)
    {
        this.Named(T("Farbe", "Colour"));
        var index = Math.Max(0, colours.ToList().FindIndex(colour => string.Equals(colour, chosen, StringComparison.OrdinalIgnoreCase)));
        var group = Guid.NewGuid().ToString("N");
        for (var at = 0; at < colours.Count; at++)
        {
            var tick = new MatIcon { Icon = "check", Size = 16, StrokeWidth = 3, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            var ring = new Border { Width = 38, Height = 38, CornerRadius = new CornerRadius(19), BorderThickness = new Thickness(2), Child = new Border { Width = 28, Height = 28, CornerRadius = new CornerRadius(14), Background = Ui.Colour(colours[at]), Child = tick } };
            var dot = new RadioButton { GroupName = group, IsChecked = at == index, Tag = colours[at], Margin = new Thickness(0, 0, 4, 4), Template = new Avalonia.Controls.Templates.FuncControlTemplate<RadioButton>((_, _) => ring) }.Named(F("Farbe {0}", "Colour {0}", at + 1));
            void Show()
            {
                tick.IsVisible = dot.IsChecked == true;
                ring.Use(Border.BorderBrushProperty, dot.IsChecked == true ? "Mat.Accent" : dot.IsFocused ? "Mat.FocusRing" : "Mat.Surface");
            }
            dot.IsCheckedChanged += (_, _) => Show();
            dot.GotFocus += (_, _) => Show();
            dot.LostFocus += (_, _) => Show();
            Show();
            _dots.Add(dot);
            Children.Add(dot);
        }
    }

    public string Chosen => _dots.FirstOrDefault(dot => dot.IsChecked == true)?.Tag as string ?? "";
}
