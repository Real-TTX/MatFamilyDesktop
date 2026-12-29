using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using MatDesktop;
using MatFamilyDesktop.Controls;
using MatFamilyDesktop.Core.Models;

namespace MatFamilyDesktop.Pages;

/// <summary>A month with the titles of its events, and beside it everything of the chosen day.</summary>
internal sealed class CalendarPage : Page
{
    private readonly ContentControl _month = new() { HorizontalContentAlignment = HorizontalAlignment.Stretch, VerticalContentAlignment = VerticalAlignment.Stretch };
    private readonly ScrollViewer _day = new() { HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
    private readonly Border _side;
    private List<Occurrence> _events = [];

    public CalendarPage(MainWindow window) : base(window, "")
    {
        var members = new Choice<long?>(T("Für wen?", "For whom?"), [(null, T("Alle", "Everybody")), .. Circle.Members.Select(member => ((long?)member.Id, member.Name))], window.Memory.CalendarMember) { MinWidth = 160, Margin = new Thickness(10, 0, 0, 0), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center };
        members.SelectionChanged += (_, _) =>
        {
            window.Memory.CalendarMember = members.Chosen;
            Draw();
        };
        Frame.SetToolbar(new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = 6,
            Children =
            {
                Ui.Icon("chevron-left", T("Vorheriger Monat", "Previous month"), () => Move(-1)), Ui.Button("calendar-today", T("Heute", "Today"), () => Turn(Words.Today)),
                Ui.Icon("chevron-right", T("Nächster Monat", "Next month"), () => Move(1)), members
            }
        });
        if (Circle.CanEdit) Frame.AddHeaderButton(Ui.Button("plus", T("Neuer Termin", "New event"), New, isPrimary: true));
        _side = new Border { Width = 300, Margin = new Thickness(16, 26, 0, 2), Child = _day };
        Frame.Body = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), Children = { _month, _side.Cell(0, 1) } };
        SizeChanged += (_, e) => _side.Width = e.NewSize.Width < 860 ? 230 : 300;
    }

    private DateOnly Day
    {
        get => Window.Memory.CalendarDay;
        set => Window.Memory.CalendarDay = value;
    }

    /// <summary>For tests.</summary>
    internal MonthGrid? Grid => _month.Content as MonthGrid;

    public override void New()
    {
        if (Circle.CanEdit) Add(Day);
    }

    private void Add(DateOnly day) => Window.Open(Place.Calendar, () => new EventPage(Window, day));
    private void Open(Occurrence item) => Window.Open(Place.Calendar, () => new EventPage(Window, item, () => Window.Go(Place.Calendar)));

    public override Task LoadAsync()
    {
        var month = new DateOnly(Day.Year, Day.Month, 1);
        Frame.Title = Words.Month(Day);
        var (from, weeks) = MonthGrid.Range(Day);
        return ShowAsync(Family.Events(from, from.AddDays(weeks * 7 - 1)), events =>
        {
            // Somebody has gone on to another month meanwhile.
            if (new DateOnly(Day.Year, Day.Month, 1) != month) return;
            _events = events;
            Draw();
        });
    }

    private void Move(int months)
    {
        var to = new DateOnly(Day.Year, Day.Month, 1).AddMonths(months);
        Turn(to.Year == Words.Today.Year && to.Month == Words.Today.Month ? Words.Today : to);
    }

    internal void Turn(DateOnly day)
    {
        var isSame = day.Year == Day.Year && day.Month == Day.Month;
        Day = day;
        if (isSame) { Draw(); return; }
        _events = [];
        Draw();
        _ = LoadAsync();
    }

    private void Draw()
    {
        var member = Window.Memory.CalendarMember;
        List<Occurrence> shown = [.. _events.Where(item => member is not { } who || item.Members.Count == 0 || item.Members.Contains(who))];
        var grid = new MonthGrid(Day, Day, shown, Circle);
        grid.Chosen += day =>
        {
            // A day at the edge belongs to another month: the grid stays, or a second click would land elsewhere.
            Day = day;
            Frame.Title = Words.Month(day);
            DrawDay(shown);
        };
        grid.Adding += day => { if (Circle.CanEdit) Add(day); };
        grid.Opening += Open;
        Frame.Title = Words.Month(Day);
        _month.Content = grid;
        DrawDay(shown);
    }

    private void DrawDay(IReadOnlyList<Occurrence> events)
    {
        var heading = Ui.Text(Words.LongDay(Day), "MatText.SectionTitle");
        heading.Margin = new Thickness(10, 0, 0, 8);
        var column = new StackPanel { Children = { heading } };
        var lines = events.Where(item => item.IsOn(Day)).Select(item => Rows.Event(item, Day, Circle, Open)).ToList();
        column.Children.AddRange(lines.Count == 0 ? [Rows.Nothing(T("An diesem Tag ist nichts.", "Nothing on this day."))] : lines);
        _day.Content = column;
    }
}
