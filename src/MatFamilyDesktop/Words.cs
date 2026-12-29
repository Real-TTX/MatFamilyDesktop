using System.Globalization;
using MatDesktop;
using MatFamilyDesktop.Core.Models;

namespace MatFamilyDesktop;

/// <summary>Days, times and the words of the family, the same ones as in the browser and on the iPhone.</summary>
internal static class Words
{
    /// <summary>The day of a test.</summary>
    internal static DateTime? Fixed { get; set; }
    public static DateTime Now => Fixed ?? DateTime.Now;
    public static DateOnly Today => DateOnly.FromDateTime(Now);

    public static string Time(TimeOnly time) => time.ToString("t", Culture);

    /// <summary>"Today", "Tomorrow", else "Tue, 5 January".</summary>
    public static string Day(DateOnly day) => (day.DayNumber - Today.DayNumber) switch
    {
        0 => T("Heute", "Today"),
        1 => T("Morgen", "Tomorrow"),
        -1 => T("Gestern", "Yesterday"),
        _ => ShortDay(day)
    };

    /// <summary>"Tue, 5 January", with the year when it is another one.</summary>
    public static string ShortDay(DateOnly day) => day.ToString("ddd", Culture).TrimEnd('.') + ", " + day.ToString(MonthDay + (day.Year == Today.Year ? "" : " yyyy"), Culture);

    /// <summary>"Tuesday, 5 January 2027".</summary>
    public static string LongDay(DateOnly day) => day.ToString("D", Culture);

    /// <summary>"5 Jan", for a week from … to ….</summary>
    public static string Brief(DateOnly day) => day.ToString(MatLanguage.IsGerman ? "d. MMM" : "d MMM", Culture);

    private static string MonthDay => MatLanguage.IsGerman ? "d. MMMM" : "d MMMM";

    public static string Month(DateOnly day) => day.ToString("MMMM yyyy", Culture);

    public static DateOnly WeekStart(DateOnly day) => day.AddDays(-(((int)day.DayOfWeek - (int)Culture.DateTimeFormat.FirstDayOfWeek + 7) % 7));

    /// <summary>"Today, 10:30".</summary>
    public static string When(DateTimeOffset value) => Day(DateOnly.FromDateTime(value.LocalDateTime)) + ", " + value.LocalDateTime.ToString("t", Culture);

    /// <summary>What an event takes of a day: "17:00 – 18:30", "all day", "from 10:00", "until 12:00".</summary>
    public static string TimeOf(Occurrence item, DateOnly day)
    {
        if (item.StartTime is not { } start) return T("ganztägig", "all day");
        var isLast = item.End == day;
        if (item.Start == day) return item.End == day && item.EndTime is { } end ? end == start ? Time(start) : $"{Time(start)} – {Time(end)}" : item.End > day ? F("ab {0}", "from {0}", Time(start)) : Time(start);
        return isLast && item.EndTime is { } till ? F("bis {0}", "until {0}", Time(till)) : T("ganztägig", "all day");
    }

    public static string Of(Role role) => role switch { Role.Admin => T("Verwalter", "Organiser"), Role.Adult => T("Erwachsene Person", "Adult"), Role.Child => T("Kind", "Child"), _ => T("Gast", "Guest") };
    public static string About(Role role) => role switch
    {
        Role.Admin => T("Darf alles, auch einladen und entfernen.", "Can do everything, also invite and remove people."),
        Role.Adult => T("Darf alles eintragen und ändern.", "Can add and change everything."),
        Role.Child => T("Macht mit, löscht aber nichts von anderen.", "Joins in, but does not delete what others made."),
        _ => T("Schaut nur, zum Beispiel Großeltern oder Babysitter.", "Only looks, for example grandparents or a babysitter.")
    };
    public static string Of(ListKind kind) => kind switch { ListKind.Shopping => T("Einkauf", "Shopping"), ListKind.Tasks => T("Aufgaben", "Tasks"), _ => T("Liste", "List") };
    public static string IconOf(ListKind kind) => kind switch { ListKind.Shopping => "cart", ListKind.Tasks => "list-checks", _ => "list" };
    public static string Of(MealKind kind) => kind switch { MealKind.Breakfast => T("Frühstück", "Breakfast"), MealKind.Lunch => T("Mittagessen", "Lunch"), MealKind.Dinner => T("Abendessen", "Dinner"), _ => T("Zwischendurch", "Snack") };

    public static string Reminder(int? minutes) => minutes switch
    {
        null => T("Keine", "None"),
        0 => T("Zum Beginn", "At the start"),
        60 => T("1 Stunde vorher", "1 hour before"),
        1440 => T("1 Tag vorher", "1 day before"),
        10080 => T("1 Woche vorher", "1 week before"),
        { } n when n % 1440 == 0 => F("{0} Tage vorher", "{0} days before", n / 1440),
        { } n when n % 60 == 0 => F("{0} Stunden vorher", "{0} hours before", n / 60),
        { } n => F("{0} Minuten vorher", "{0} minutes before", n)
    };

    public static string Names(IEnumerable<string> names)
    {
        var all = names.ToList();
        return all.Count < 2 ? string.Concat(all) : string.Join(", ", all.SkipLast(1)) + T(" und ", " and ") + all[^1];
    }

    /// <summary>"17:00", "17.30", "1730" or "17"; null for none, false for something else.</summary>
    public static bool TryTime(string? text, out TimeOnly? time)
    {
        time = null;
        var typed = (text ?? "").Trim().Replace('.', ':');
        if (typed.Length == 0) return true;
        if (TimeOnly.TryParse(typed, Culture, DateTimeStyles.AllowWhiteSpaces, out var found) && typed.Contains(':')) return (time = found) is not null;
        if (!typed.All(char.IsAsciiDigit) || typed.Length > 4) return false;
        var (hours, minutes) = typed.Length <= 2 ? (int.Parse(typed, CultureInfo.InvariantCulture), 0) : (int.Parse(typed[..^2], CultureInfo.InvariantCulture), int.Parse(typed[^2..], CultureInfo.InvariantCulture));
        if (hours > 23 || minutes > 59) return false;
        time = new TimeOnly(hours, minutes);
        return true;
    }
}
