using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using MatDesktop;
using MatFamilyDesktop.Controls;
using MatFamilyDesktop.Core.Business;
using MatFamilyDesktop.Core.Models;

namespace MatFamilyDesktop.Pages;

/// <summary>An event: a new one, or one that is changed; whoever only looks reads it here.</summary>
internal sealed class EventPage : Page
{
    private static readonly int[] Reminders = [0, 10, 30, 60, 120, 1440, 2880, 10080];
    private readonly Occurrence? _time;
    private readonly Action _back;
    private readonly DateOnly _day;
    private bool _isShown;

    /// <summary>A new one.</summary>
    public EventPage(MainWindow window, DateOnly day) : base(window, T("Neuer Termin", "New event"))
    {
        (_day, _back) = (day, () => window.Go(Place.Calendar));
        Edit(null);
    }

    public EventPage(MainWindow window, Occurrence time, Action back) : base(window, time.Title)
    {
        (_time, _day, _back) = (time, time.Date, back);
        Frame.SetFooter(new MatActionBar { Children = { Back(back) } });
    }

    // Once it is shown it belongs to whoever types in it.
    public override Task LoadAsync() => _time is not { EventId: { } id } || _isShown ? Task.CompletedTask : TryAsync(async () =>
    {
        Core.Models.EventDetail item;
        try { item = await Family.AskAsync(Family.Event(id), Left); }
        catch (HttpRequestException) when (Family.Kept(Family.Event(id)) is { } kept) { item = kept; }
        _isShown = true;
        if (Circle.CanEdit) Edit(item);
        else Read(item);
    }, isAsking: true);

    /// <summary>The first and the last day of the time that was opened.</summary>
    private (DateOnly First, DateOnly Last) DaysOf(EventDetail item)
    {
        var first = item.Rule is null ? item.Start : _day;
        return (first, first.AddDays(item.End.DayNumber - item.Start.DayNumber));
    }

    private void Read(EventDetail item)
    {
        var (first, last) = DaysOf(item);
        string At(DateOnly day, TimeOnly? time) => time is { } at ? $"{Words.LongDay(day)}, {Words.Time(at)}" : Words.LongDay(day);
        List<MatFact> facts = [new MatFact(T("Wann", "When"), first == last ? At(first, item.StartTime) + (item.EndTime is { } end && end != item.StartTime ? " – " + Words.Time(end) : "") : $"{At(first, item.StartTime)} – {At(last, item.EndTime)}")];
        if (item.RuleText is { Length: > 0 } rule) facts.Add(new MatFact(T("Wiederholen", "Repeat"), rule));
        if (item.Location is { Length: > 0 } place) facts.Add(new MatFact(T("Wo", "Where"), place));
        facts.Add(new MatFact(T("Wer", "Who"), item.Members.Count == 0 ? T("Die ganze Familie", "The whole family") : Words.Names(item.Members.Select(id => Circle.Find(id)?.Name).OfType<string>())));
        if (item.Notes is { Length: > 0 } notes) facts.Add(new MatFact(T("Notizen", "Notes"), notes));
        Frame.Title = item.Title;
        Frame.Body = MatPage.FormBody(Ui.Card(new MatFacts { LabelWidth = 120, Facts = facts }), 680);
    }

    private void Edit(EventDetail? item)
    {
        var (first, last) = item is null ? (_day, _day) : DaysOf(item);
        var hour = _day == Words.Today ? Math.Min(Words.Now.Hour + 1, 22) : 10;
        var title = new TextBox { Text = item?.Title ?? "", MaxLength = 200 };
        var isAllDay = new ToggleSwitch { IsChecked = item is { StartTime: null } }.Named(T("Ganztägig", "All day"));
        var start = new MatDateField(T("Beginn", "Start"));
        var end = new MatDateField(T("Ende", "End"));
        start.Show(first);
        end.Show(last);
        var startTime = new TimeField(T("Beginn, Uhrzeit", "Start, time"), item is null ? new TimeOnly(hour, 0) : item.StartTime ?? new TimeOnly(10, 0));
        var endTime = new TimeField(T("Ende, Uhrzeit", "End, time"), item is null ? new TimeOnly(hour + 1, 0) : item.EndTime ?? item.StartTime ?? new TimeOnly(11, 0));
        var place = new TextBox { Text = item?.Location ?? "", MaxLength = 200 };
        var notes = new TextBox { Text = item?.Notes ?? "", AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, MinHeight = 90, MaxLength = 4000 };
        var rule = new RuleField(item?.Rule, first);
        var reminder = new Choice<int?>(T("Erinnerung", "Reminder"), Reminders.Append(item?.Reminder ?? 0).Distinct().Order().Select(minutes => ((int?)minutes, Words.Reminder(minutes))).Prepend((null, Words.Reminder(null))), item is null ? 60 : item.Reminder);
        var people = new PeopleChoice(Circle.Members, item?.Members ?? []);
        var isPrivate = new CheckBox { Content = T("Nur die Gewählten sehen ihn", "Only those chosen see it"), IsChecked = item?.IsPrivate == true };
        var isSeries = item?.Rule is not null;
        var scope = new Choice<SeriesScope>(T("Gilt für", "Applies to"),
            [(SeriesScope.One, T("Nur diesen Termin", "Only this event")), (SeriesScope.Following, T("Diesen und alle folgenden", "This and the following")), (SeriesScope.All, T("Die ganze Serie", "All of the series"))], SeriesScope.One);

        StackPanel When(MatDateField day, TimeField time) => new() { Orientation = Orientation.Horizontal, Spacing = 10, Children = { day, time } };
        var form = new StackPanel { Spacing = 16 };
        form.Children.Add(Fields.Add("title", T("Was?", "What?"), title));
        if (isSeries) form.Children.Add(Fields.Add("scope", T("Gilt für", "Applies to"), scope));
        form.Children.Add(MatFormFields.Pair(Fields.Add("start", T("Beginn", "Start"), When(start, startTime)), Fields.Add("end", T("Ende", "End"), When(end, endTime))));
        form.Children.Add(MatFormFields.SwitchRow(T("Ganztägig", "All day"), null, isAllDay, isLast: true));
        form.Children.Add(Fields.Add("location", T("Wo?", "Where?"), place));
        form.Children.Add(rule);
        form.Children.Add(Fields.Add("reminder", T("Erinnerung", "Reminder"), reminder));
        form.Children.Add(Fields.Add("members", T("Für wen?", "For whom?"), new StackPanel { Children = { people, isPrivate } }, T("Niemand gewählt: für die ganze Familie.", "Nobody chosen: for the whole family.")));
        form.Children.Add(Fields.Add("notes", T("Notizen", "Notes"), notes));

        void Show()
        {
            (startTime.IsVisible, endTime.IsVisible) = (isAllDay.IsChecked != true, isAllDay.IsChecked != true);
            rule.IsVisible = !isSeries || scope.Chosen != SeriesScope.One;
            isPrivate.IsVisible = people.Chosen.Count > 0;
        }
        isAllDay.IsCheckedChanged += (_, _) => Show();
        scope.SelectionChanged += (_, _) => Show();
        people.Changed += Show;
        // The event keeps its length.
        var before = first;
        start.Chosen += day =>
        {
            if (day is not { } to) return;
            end.Show((end.Value ?? to).AddDays(to.DayNumber - before.DayNumber));
            before = to;
            rule.Starts(to);
        };
        var beforeTime = startTime.Time;
        startTime.LostFocus += (_, _) =>
        {
            if (startTime.Time is { } to && beforeTime is { } from && endTime.Time is { } till && to != from && start.Value == end.Value)
            {
                var length = till - from;
                endTime.Text = Words.Time(to.ToTimeSpan() + length < TimeSpan.FromDays(1) ? to.Add(length) : new TimeOnly(23, 59));
            }
            beforeTime = startTime.Time ?? beforeTime;
        };
        Show();

        async Task SaveAsync()
        {
            var isTimed = isAllDay.IsChecked != true;
            if (isTimed && (!startTime.IsValid || startTime.Time is null)) throw new FormException("start", T("Gib eine Uhrzeit ein, zum Beispiel 17:00.", "Enter a time, for example 17:00."));
            if (isTimed && !endTime.IsValid) throw new FormException("end", T("Gib eine Uhrzeit ein, zum Beispiel 18:30.", "Enter a time, for example 18:30."));
            var input = new EventInput(title.Text ?? "", start.Value ?? first, isTimed ? startTime.Time : null, end.Value, isTimed ? endTime.Time : null, place.Text ?? "", notes.Text ?? "", rule.Text, isPrivate.IsChecked == true && people.Chosen.Count > 0, reminder.Chosen, people.Chosen);
            if (item is null) await Family.AddEventAsync(input, Left);
            else await Family.SaveEventAsync(item.Id, input, _day, isSeries ? scope.Chosen : SeriesScope.All, Left);
            Window.Memory.CalendarDay = input.Start;
        }

        Frame.Title = item is null ? T("Neuer Termin", "New event") : T("Termin bearbeiten", "Edit event");
        Frame.Body = MatPage.FormBody(form);
        Frame.SetFooter(MatPage.FormActions(Save(SaveAsync, _back), Back(_back), item is not { CanDelete: true } ? null : Delete(T("Termin löschen", "Delete event"), isSeries ? T("Gelöscht wird, was oben unter „Gilt für“ gewählt ist.", "What is chosen above under “Applies to” is deleted.") : T("Der Termin verschwindet bei allen.", "The event disappears for everybody."), () => Family.DeleteEventAsync(item.Id, _day, isSeries ? scope.Chosen : SeriesScope.All, Left), _back)));
        if (item is null) AttachedToVisualTree += (_, _) => Ui.Post(() => title.Focus());
    }
}
