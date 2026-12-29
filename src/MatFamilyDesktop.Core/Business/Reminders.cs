using MatFamilyDesktop.Core.Infrastructure;
using MatFamilyDesktop.Core.Models;
using MatFamilyDesktop.Core.Server;

namespace MatFamilyDesktop.Core.Business;

/// <summary>What is to be said next to the clock.</summary>
public sealed record Note(string Title, string Text, NotePlace Place);
public enum NotePlace { Calendar, Lists, Board }

/// <summary>Reminds of events and tasks at their time and says when somebody has posted something, in every circle of the person. The rules are those of the server (NotificationService).</summary>
public sealed class Reminders(MatFamilyApp app)
{
    /// <summary>When an all-day event begins for its reminder.</summary>
    private static readonly TimeOnly Morning = new(9, 0);
    /// <summary>What is older than this is not said any more: the computer was off or asleep.</summary>
    private static readonly TimeSpan Late = TimeSpan.FromMinutes(30);
    private static readonly TimeSpan Fresh = TimeSpan.FromMinutes(10);
    private readonly HashSet<string> _told = [];
    private readonly Dictionary<long, long> _newestPost = [];
    private List<(string Key, DateTime At, Note Note)> _due = [];
    private DateTimeOffset _loaded;

    /// <summary>Something has changed: look again next time.</summary>
    public void Forget() => _loaded = default;

    /// <summary>Asked every few seconds.</summary>
    /// <returns>What is to be said now, once.</returns>
    public async Task<IReadOnlyList<Note>> LookAsync(CancellationToken cancellationToken)
    {
        var settings = app.Settings.Read();
        if (!app.IsConnected || !settings.TellsReminders && !settings.TellsPosts) return [];
        List<Note> notes = [];
        var now = app.Time.GetUtcNow();
        if (now - _loaded > Fresh)
        {
            _loaded = now;
            await LoadAsync(settings, notes, cancellationToken);
        }
        var clock = app.Time.GetLocalNow().DateTime;
        foreach (var (key, at, note) in _due.Where(item => item.At <= clock && clock - item.At < Late))
            if (settings.TellsReminders && _told.Add(key)) notes.Add(note);
        return notes;
    }

    private async Task LoadAsync(AppSettings settings, List<Note> notes, CancellationToken cancellationToken)
    {
        if (app.Family.Me is not { } me) return;
        var today = DateOnly.FromDateTime(app.Time.GetLocalNow().DateTime);
        List<(string, DateTime, Note)> due = [];
        foreach (var entry in me.Circles)
        {
            var circle = await app.Family.DetailOfAsync(entry.Id, cancellationToken);
            if (settings.TellsReminders)
            {
                // The longest reminder is a week.
                foreach (var time in await app.Family.EventsOfAsync(entry.Id, today, today.AddDays(8), cancellationToken))
                {
                    if (time is not { EventId: { } id, Reminder: { } minutes } || !(time.Members.Contains(circle.MemberId) || time.Members.Count == 0 && circle.CanEdit)) continue;
                    var words = time.StartTime is { } start ? $"{DayWord(time.Start, today)}, {start.ToString("t", CoreLanguage.Culture)}" : DayWord(time.Start, today);
                    due.Add(($"e{id}@{time.Date:yyyyMMdd}@{time.Start:yyyyMMdd}{time.StartTime:HHmm}", time.Start.ToDateTime(time.StartTime ?? Morning).AddMinutes(-minutes),
                        new Note(time.Title, time.Location is { Length: > 0 } place ? $"{words} · {place}" : words, NotePlace.Calendar)));
                }
                foreach (var task in await app.Family.TasksOfAsync(entry.Id, today.AddDays(1), cancellationToken))
                    if (task is { Done: false, Due: { } day, DueTime: { } at }) due.Add(($"t{task.Id}@{day:yyyyMMdd}{at:HHmm}", day.ToDateTime(at), new Note(task.Text, $"{DayWord(day, today)}, {at.ToString("t", CoreLanguage.Culture)}", NotePlace.Lists)));
            }
            if (!settings.TellsPosts) continue;
            var posts = (await app.Family.NewestPostsOfAsync(entry.Id, cancellationToken)).Posts;
            var newest = posts.Count == 0 ? 0 : posts.Max(post => post.Id);
            // What was there before this program started is not news.
            if (_newestPost.TryGetValue(entry.Id, out var known))
                notes.AddRange(posts.Where(post => post.Id > known && post.Author != circle.MemberId).Reverse()
                    .Select(post => new Note(post.AuthorName, post.Text.Length > 0 ? post.Text : T("Neue Fotos auf der Pinnwand", "New photos on the board"), NotePlace.Board)));
            _newestPost[entry.Id] = newest;
        }
        _due = due;
    }

    private static string DayWord(DateOnly day, DateOnly today) => (day.DayNumber - today.DayNumber) switch
    {
        0 => T("Heute", "Today"),
        1 => T("Morgen", "Tomorrow"),
        _ => day.ToString("D", CoreLanguage.Culture)
    };
}
