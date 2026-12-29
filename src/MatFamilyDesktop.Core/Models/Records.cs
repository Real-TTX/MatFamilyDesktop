using System.Text.Json.Serialization;

namespace MatFamilyDesktop.Core.Models;

// What MatFamily answers (docs/APP-API.md there, AppRecords.cs). The names are those of the JSON.

public sealed record Person(long Id, string Name, string Email, string Language, string TimeZone);

public sealed record Aisle(int Id, string Name);

public enum Role { Admin, Adult, Child, Guest }

public sealed record CircleEntry(long Id, string Name, string Color, Role Role, int Members);

public sealed record Me(Person Person, IReadOnlyList<CircleEntry> Circles, long? Current, IReadOnlyList<string> Colors, IReadOnlyList<Aisle> Aisles, IReadOnlyList<string> Features);

public sealed record Member(long Id, string Name, string Initials, string Color, Role Role, DateOnly? Birthday, bool HasAccount, bool IsMe);

public sealed record Circle(long Id, string Name, string Color, Role Role, long MemberId, IReadOnlyList<Member> Members)
{
    [JsonIgnore] public bool CanEdit => Role != Role.Guest;
    [JsonIgnore] public bool IsAdmin => Role == Role.Admin;
    public Member? Find(long? id) => id is null ? null : Members.FirstOrDefault(member => member.Id == id);
}

public sealed record Invitation(long Id, string Url, Role Role, long? MemberId, DateTimeOffset Expires);

/// <summary>What an invitation is for, before somebody accepts it.</summary>
public sealed record InvitationLook(string CircleName, string? InvitedBy, bool AlreadyMember, long CircleId);

/// <summary>One time an event takes place; a birthday has no event.</summary>
/// <param name="Date">The day the series names: with the event it names this one time.</param>
/// <param name="Reminder">In minutes before.</param>
public sealed record Occurrence(long? EventId, DateOnly Date, string Title, DateOnly Start, TimeOnly? StartTime, DateOnly End, TimeOnly? EndTime, string? Location, bool Repeats, bool IsPrivate,
    IReadOnlyList<long> Members, int? Reminder)
{
    [JsonIgnore] public bool IsBirthday => EventId is null;
    public bool IsOn(DateOnly day) => Start <= day && End >= day;
}

public sealed record EventDetail(long Id, string Title, DateOnly Start, TimeOnly? StartTime, DateOnly End, TimeOnly? EndTime, string? Location, string? Notes, string? Rule, string? RuleText, bool IsPrivate,
    int? Reminder, IReadOnlyList<long> Members, bool CanDelete);

/// <summary>Which times of a series a change is for.</summary>
public enum SeriesScope { One, Following, All }

public enum ListKind { Shopping, Tasks, Other }

public sealed record FamilyList(long Id, string Name, ListKind Kind, string Color, int Open, int Done);

public sealed record ListItem(long Id, long ListId, string Text, string? Quantity, int Aisle, string? AisleName, string? Notes, long? Assignee, DateOnly? Due, TimeOnly? DueTime, string? Rule, string? RuleText,
    bool Done, DateTimeOffset? DoneAt);

public sealed record ListDetail(FamilyList List, IReadOnlyList<ListItem> Items);

public sealed record Recipe(long Id, string Name, int Servings, int? Minutes, bool Favorite, long? Photo);

/// <param name="Ingredients">As they were typed, for <paramref name="Servings"/>.</param>
/// <param name="For">For how many the <paramref name="Lines"/> are.</param>
public sealed record RecipeDetail(long Id, string Name, int Servings, int? Minutes, bool Favorite, long? Photo, string Ingredients, string Steps, string? Source, int For, IReadOnlyList<string> Lines)
{
    [JsonIgnore] public IReadOnlyList<string> StepLines => Steps.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
}

public enum MealKind { Breakfast, Lunch, Dinner, Snack }

public sealed record Meal(long Id, DateOnly Date, MealKind Kind, string Text, long? RecipeId, string Title);

public sealed record Photo(long Id, int Width, int Height);

public sealed record Comment(long Id, long Author, string AuthorName, string Text, DateTimeOffset Created, bool CanDelete);

public sealed record Post(long Id, long Author, string AuthorName, string AuthorColor, string Text, DateTimeOffset Created, IReadOnlyList<Photo> Photos, int Likes, bool Liked, IReadOnlyList<Comment> Comments, bool CanDelete);

public sealed record PostPage(IReadOnlyList<Post> Posts, bool More);

/// <summary>The start page: what is today, what comes, what is to do.</summary>
public sealed record Home(DateOnly Today, IReadOnlyList<Occurrence> Now, IReadOnlyList<Occurrence> Soon, IReadOnlyList<ListItem> Tasks, IReadOnlyList<FamilyList> Lists, IReadOnlyList<Meal> Meals, IReadOnlyList<Post> Posts);

// What the person has typed into a form.

public sealed record EventInput(string Title, DateOnly Start, TimeOnly? StartTime, DateOnly? End, TimeOnly? EndTime, string Location, string Notes, string? Rule, bool IsPrivate, int? Reminder, IReadOnlyList<long> Members);
public sealed record ItemInput(string Text, string? Quantity, int? Aisle, string? Notes, long? Assignee, DateOnly? Due, TimeOnly? DueTime, string? Rule);
public sealed record MemberInput(string Name, string Color, Role Role, DateOnly? Birthday);
public sealed record MealInput(DateOnly Date, MealKind Kind, string Text, long? RecipeId);
public sealed record RecipeInput(string Name, string Ingredients, string Steps, int Servings, int? Minutes, string Source, bool Favorite);

/// <summary>A picture the person has chosen.</summary>
public sealed record Picture(string Name, byte[] Data);
