using System.Globalization;
using MatFamilyDesktop.Core.Infrastructure;
using MatFamilyDesktop.Core.Models;
using MatFamilyDesktop.Core.Server;

namespace MatFamilyDesktop.Core.Business;

public enum FamilyState
{
    /// <summary>This computer is connected to no MatFamily.</summary>
    NotConnected,
    /// <summary>The first answer has not come yet.</summary>
    Connecting,
    Connected,
    /// <summary>The server does not answer; the last answers are shown.</summary>
    Away,
    /// <summary>The server does not know this computer any more.</summary>
    SignedOut,
    /// <summary>Linux: the token lies in a closed keyring; the last answers are shown.</summary>
    Locked
}

/// <summary>A question to the server whose last answer is kept.</summary>
public sealed record Question<T>(string Path);

/// <summary>The family as the window sees it: who is signed in, the circle that is shown, and everything that can be asked and changed in it. Events come on any thread.</summary>
public sealed class Family(MatFamilyApp app) : IDisposable
{
    private static readonly Question<Me> AboutMe = new("me");
    private readonly SemaphoreSlim _refreshing = new(1, 1);
    private CancellationTokenSource? _listening;
    private Task _listener = Task.CompletedTask;

    public Me? Me { get; private set; }
    /// <summary>The circle that is shown; null as long as the person is in none.</summary>
    public Circle? Circle { get; private set; }
    public FamilyState State { get; private set; } = FamilyState.NotConnected;
    /// <summary>When the last answer came.</summary>
    public DateTimeOffset? LastAnswer { get; private set; }

    /// <summary>The state, the person or the circle is another one.</summary>
    public event Action? Changed;
    /// <summary>Somebody has changed something in a circle: what is shown may be old.</summary>
    public event Action? ChangedElsewhere;

    public IReadOnlyList<string> Colors => Me?.Colors ?? [];

    // ---------------------------------------------------------------------------------------- the connection

    /// <summary>Shows what is kept at once, asks the server and listens for changes from then on.</summary>
    public void Start()
    {
        if (!app.IsConnected)
        {
            (Me, Circle, LastAnswer) = (null, null, null);
            Become(FamilyState.NotConnected);
            Changed?.Invoke();
            return;
        }
        app.Kept.CleanUp();
        Me = Kept(AboutMe);
        LastAnswer = app.Kept.Time(AboutMe.Path);
        if (ChosenCircle() is { } chosen) Circle = Kept(CircleOf(chosen));
        State = FamilyState.Connecting;
        Changed?.Invoke();
        _listening = new CancellationTokenSource();
        var stop = _listening.Token;
        _listener = Task.Run(() => ListenAsync(stop), CancellationToken.None);
    }

    public async Task StopAsync()
    {
        _listening?.Cancel();
        try { await _listener; }
        catch (OperationCanceledException) { }
        _listening?.Dispose();
        _listening = null;
    }

    /// <summary>Holds the line on which the server says that something has changed. While it is down it tries again, a little later each time.</summary>
    private async Task ListenAsync(CancellationToken cancellationToken)
    {
        var pause = TimeSpan.FromSeconds(2);
        while (!cancellationToken.IsCancellationRequested)
        {
            try
            {
                await app.OpenKeyringAsync(() => Become(FamilyState.Locked), cancellationToken);
                await RefreshAsync(cancellationToken);
                await app.Client().ListenAsync(() =>
                {
                    pause = TimeSpan.FromSeconds(2);
                    // What happened while there was no line.
                    ChangedElsewhere?.Invoke();
                }, () => _ = OnChangedAsync(cancellationToken), cancellationToken);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { return; }
            catch (Exception exception) when (exception is HttpRequestException or IOException or FamilyException or NotConnectedException or OperationCanceledException)
            {
                Learn(exception);
                app.LogFor<Family>().LogInformation("No line to the server: {Reason}", exception.Message);
                if (State == FamilyState.SignedOut) return;
            }
            try { await Task.Delay(pause, app.Time, cancellationToken); }
            catch (OperationCanceledException) { return; }
            pause = pause * 2 < TimeSpan.FromMinutes(1) ? pause * 2 : TimeSpan.FromMinutes(1);
        }
    }

    private async Task OnChangedAsync(CancellationToken cancellationToken)
    {
        try { await RefreshAsync(cancellationToken); }
        catch (Exception exception) when (exception is HttpRequestException or FamilyException or NotConnectedException or OperationCanceledException) { }
        ChangedElsewhere?.Invoke();
    }

    /// <summary>Asks anew who the person is, their circles and the members of the one shown.</summary>
    public async Task RefreshAsync(CancellationToken cancellationToken = default)
    {
        await _refreshing.WaitAsync(cancellationToken);
        try
        {
            Me = await AskAsync(AboutMe, cancellationToken);
            Circle = ChosenCircle() is { } chosen ? await AskAsync(CircleOf(chosen), cancellationToken) : null;
        }
        finally { _refreshing.Release(); }
        Changed?.Invoke();
    }

    private long? ChosenCircle()
    {
        if (Me is not { Circles.Count: > 0 } me) return null;
        var saved = app.Settings.Read().Circle;
        return me.Circles.Any(circle => circle.Id == saved) ? saved : me.Current is { } current && me.Circles.Any(circle => circle.Id == current) ? current : me.Circles[0].Id;
    }

    /// <summary>Shows another circle.</summary>
    public async Task ChooseAsync(long circle, CancellationToken cancellationToken = default)
    {
        app.Settings.Update(settings => settings with { Circle = circle });
        Circle = Kept(CircleOf(circle)) ?? Circle;
        Changed?.Invoke();
        await RefreshAsync(cancellationToken);
        await SendAsync(HttpMethod.Post, $"circles/{Text(circle)}/select", null, cancellationToken);
    }

    /// <summary>An answer or its absence says how the connection is.</summary>
    private void Learn(Exception? exception)
    {
        if (exception is null) LastAnswer = app.Time.GetUtcNow();
        Become(exception switch
        {
            FamilyException { IsSignedOut: true } => FamilyState.SignedOut,
            NotConnectedException { IsKeyringLocked: true } => FamilyState.Locked,
            NotConnectedException => FamilyState.NotConnected,
            null or FamilyException => FamilyState.Connected,
            _ => FamilyState.Away
        });
    }

    private void Become(FamilyState state)
    {
        if (State == state) return;
        State = state;
        Changed?.Invoke();
    }

    // ---------------------------------------------------------------------------------------- asking and changing

    /// <summary>The last answer, without asking.</summary>
    public T? Kept<T>(Question<T> question) where T : class
    {
        if (app.Kept.Read(question.Path) is not { } answer) return null;
        try { return FamilyClient.Read<T>(answer); }
        // Kept by a version that saw it differently.
        catch (FamilyException) { return null; }
    }

    public async Task<T> AskAsync<T>(Question<T> question, CancellationToken cancellationToken = default) where T : class => (await RenewAsync(question, cancellationToken)).Value;

    /// <summary>Shows the last answer at once and the present one when it says something else.</summary>
    public async Task ShowAsync<T>(Question<T> question, Action<T> show, CancellationToken cancellationToken) where T : class
    {
        var kept = Kept(question);
        if (kept is not null) show(kept);
        var (value, isNew) = await RenewAsync(question, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        if (isNew || kept is null) show(value);
    }

    private async Task<(T Value, bool IsNew)> RenewAsync<T>(Question<T> question, CancellationToken cancellationToken) where T : class
    {
        var answer = await RunAsync(client => client.GetAsync(question.Path, cancellationToken));
        var value = FamilyClient.Read<T>(answer);
        var isNew = app.Kept.Save(question.Path, answer);
        if (!isNew) app.Kept.Touch(question.Path);
        return (value, isNew);
    }

    private Task SendAsync(HttpMethod method, string path, object? body, CancellationToken cancellationToken) => RunAsync(async client =>
    {
        await client.SendAsync(method, path, body, cancellationToken);
        return true;
    });

    private Task<T> SendAsync<T>(HttpMethod method, string path, object? body, CancellationToken cancellationToken) => RunAsync(client => client.SendAsync<T>(method, path, body, cancellationToken));

    private async Task<T> RunAsync<T>(Func<FamilyClient, Task<T>> work)
    {
        try
        {
            var result = await work(app.Client());
            Learn(null);
            return result;
        }
        catch (Exception exception) when (exception is HttpRequestException or FamilyException or NotConnectedException)
        {
            Learn(exception);
            throw;
        }
    }

    private static string Text(long number) => number.ToString(CultureInfo.InvariantCulture);
    private static string Text(DateOnly day) => day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    private static Question<Circle> CircleOf(long circle) => new("circles/" + Text(circle));
    /// <summary>A path in the circle that is shown.</summary>
    private string Here(string path) => $"circles/{Text((Circle ?? throw new NotConnectedException()).Id)}/{path}";

    // today
    public Question<Home> Home() => new(Here("home"));

    // calendar
    public Question<List<Occurrence>> Events(DateOnly from, DateOnly to) => new(Here($"events?from={Text(from)}&to={Text(to)}"));
    public Question<EventDetail> Event(long id) => new(Here("events/" + Text(id)));
    public Task<EventDetail> AddEventAsync(EventInput input, CancellationToken cancellationToken = default) => SendAsync<EventDetail>(HttpMethod.Post, Here("events"), input, cancellationToken);
    /// <param name="date">The time of the series that was opened.</param>
    public Task<EventDetail> SaveEventAsync(long id, EventInput input, DateOnly date, SeriesScope scope, CancellationToken cancellationToken = default) => SendAsync<EventDetail>(HttpMethod.Put, Here("events/" + Text(id)), new
    {
        input.Title, input.Start, input.StartTime, input.End, input.EndTime, input.Location, input.Notes, input.Rule, input.IsPrivate, input.Reminder, input.Members, Date = date, Scope = scope
    }, cancellationToken);
    public Task DeleteEventAsync(long id, DateOnly date, SeriesScope scope, CancellationToken cancellationToken = default) =>
        SendAsync(HttpMethod.Delete, Here($"events/{Text(id)}?date={Text(date)}&scope={scope.ToString().ToLowerInvariant()}"), null, cancellationToken);

    // lists
    public Question<List<FamilyList>> Lists() => new(Here("lists"));
    public Question<ListDetail> List(long id) => new(Here("lists/" + Text(id)));
    public Task<ListDetail> SaveListAsync(long? id, string name, ListKind kind, string color, CancellationToken cancellationToken = default) =>
        id is { } known ? SendAsync<ListDetail>(HttpMethod.Put, Here("lists/" + Text(known)), new { name, kind, color }, cancellationToken) : SendAsync<ListDetail>(HttpMethod.Post, Here("lists"), new { name, kind, color }, cancellationToken);
    public Task DeleteListAsync(long id, CancellationToken cancellationToken = default) => SendAsync(HttpMethod.Delete, Here("lists/" + Text(id)), null, cancellationToken);
    /// <param name="text">One entry per line, "2 l milk".</param>
    public Task<ListDetail> AddItemsAsync(long list, string text, CancellationToken cancellationToken = default) => SendAsync<ListDetail>(HttpMethod.Post, Here($"lists/{Text(list)}/items"), new { text }, cancellationToken);
    public Task<ListDetail> ClearListAsync(long list, CancellationToken cancellationToken = default) => SendAsync<ListDetail>(HttpMethod.Post, Here($"lists/{Text(list)}/clear"), null, cancellationToken);
    public Task<ListItem> CheckAsync(long item, bool done, CancellationToken cancellationToken = default) => SendAsync<ListItem>(HttpMethod.Post, Here($"items/{Text(item)}/check"), new { done }, cancellationToken);
    public Task<ListItem> SaveItemAsync(long item, ItemInput input, CancellationToken cancellationToken = default) => SendAsync<ListItem>(HttpMethod.Put, Here("items/" + Text(item)), input, cancellationToken);
    public Task DeleteItemAsync(long item, CancellationToken cancellationToken = default) => SendAsync(HttpMethod.Delete, Here("items/" + Text(item)), null, cancellationToken);

    // kitchen
    public Question<List<Recipe>> Recipes() => new(Here("recipes"));
    public Question<RecipeDetail> Recipe(long id, int? servings = null) => new(Here("recipes/" + Text(id) + (servings is { } many ? "?servings=" + Text(many) : "")));
    public Task<RecipeDetail> SaveRecipeAsync(long? id, RecipeInput input, Picture? photo, bool removePhoto, CancellationToken cancellationToken = default)
    {
        List<KeyValuePair<string, string>> fields =
        [
            new("name", input.Name), new("ingredients", input.Ingredients), new("steps", input.Steps), new("servings", Text(input.Servings)), new("minutes", input.Minutes is { } minutes ? Text(minutes) : ""),
            new("source", input.Source), new("favorite", input.Favorite ? "true" : "false"), new("removePhoto", removePhoto ? "true" : "false")
        ];
        var form = FamilyClient.Form(fields, photo is null ? [] : [new("photo", photo)]);
        return SendAsync<RecipeDetail>(id is null ? HttpMethod.Post : HttpMethod.Put, Here(id is { } known ? "recipes/" + Text(known) : "recipes"), form, cancellationToken);
    }
    public Task FavoriteAsync(long recipe, bool on, CancellationToken cancellationToken = default) => SendAsync(HttpMethod.Post, Here($"recipes/{Text(recipe)}/favorite"), new { on }, cancellationToken);
    public Task DeleteRecipeAsync(long id, CancellationToken cancellationToken = default) => SendAsync(HttpMethod.Delete, Here("recipes/" + Text(id)), null, cancellationToken);
    public Question<List<Meal>> Meals(DateOnly from, DateOnly to) => new(Here($"meals?from={Text(from)}&to={Text(to)}"));
    /// <summary>The ingredients of these days, added up.</summary>
    public Question<List<string>> Needs(DateOnly from, DateOnly to) => new(Here($"meals/needs?from={Text(from)}&to={Text(to)}"));
    public Task<Meal> SaveMealAsync(long? id, MealInput input, CancellationToken cancellationToken = default) =>
        SendAsync<Meal>(id is null ? HttpMethod.Post : HttpMethod.Put, Here(id is { } known ? "meals/" + Text(known) : "meals"), input, cancellationToken);
    public Task DeleteMealAsync(long id, CancellationToken cancellationToken = default) => SendAsync(HttpMethod.Delete, Here("meals/" + Text(id)), null, cancellationToken);
    /// <summary>Puts lines onto a shopping list.</summary>
    public Task<ListDetail> ShopAsync(long list, IReadOnlyList<string> lines, CancellationToken cancellationToken = default) => SendAsync<ListDetail>(HttpMethod.Post, Here("shop"), new { listId = list, lines }, cancellationToken);

    // board
    public Question<PostPage> Posts(long? before = null) => new(Here("posts" + (before is { } id ? "?before=" + Text(id) : "")));
    public Task<Post> AddPostAsync(string text, IReadOnlyList<Picture> photos, CancellationToken cancellationToken = default) =>
        SendAsync<Post>(HttpMethod.Post, Here("posts"), FamilyClient.Form([new("text", text)], photos.Select(photo => new KeyValuePair<string, Picture>("photos", photo))), cancellationToken);
    public Task DeletePostAsync(long id, CancellationToken cancellationToken = default) => SendAsync(HttpMethod.Delete, Here("posts/" + Text(id)), null, cancellationToken);
    public Task<Post> LikeAsync(long post, bool on, CancellationToken cancellationToken = default) => SendAsync<Post>(HttpMethod.Post, Here($"posts/{Text(post)}/like"), new { on }, cancellationToken);
    public Task<Post> CommentAsync(long post, string text, CancellationToken cancellationToken = default) => SendAsync<Post>(HttpMethod.Post, Here($"posts/{Text(post)}/comments"), new { text }, cancellationToken);
    public Task DeleteCommentAsync(long id, CancellationToken cancellationToken = default) => SendAsync(HttpMethod.Delete, Here("comments/" + Text(id)), null, cancellationToken);

    /// <summary>A picture never changes: once it is here nobody is asked again.</summary>
    public async Task<byte[]> PhotoAsync(long id, CancellationToken cancellationToken = default)
    {
        var path = "photos/" + Text(id);
        if (app.Kept.Read(path) is { } known) return known;
        var data = await RunAsync(client => client.GetAsync(path, cancellationToken));
        app.Kept.Save(path, data);
        return data;
    }

    // the family itself
    public async Task<CircleEntry> AddCircleAsync(string name, string color, CancellationToken cancellationToken = default)
    {
        var made = await SendAsync<Circle>(HttpMethod.Post, "circles", new { name, color }, cancellationToken);
        await ChooseAsync(made.Id, cancellationToken);
        return new CircleEntry(made.Id, made.Name, made.Color, made.Role, made.Members.Count);
    }
    public async Task SaveCircleAsync(string name, string color, CancellationToken cancellationToken = default)
    {
        await SendAsync(HttpMethod.Put, Here("").TrimEnd('/'), new { name, color }, cancellationToken);
        await RefreshAsync(cancellationToken);
    }
    public Task DeleteCircleAsync(CancellationToken cancellationToken = default) => LeaveAsync(Here("").TrimEnd('/'), cancellationToken);
    /// <summary>The person goes, the circle stays.</summary>
    public Task LeaveCircleAsync(CancellationToken cancellationToken = default) => LeaveAsync(Here("members/" + Text(Circle!.MemberId)), cancellationToken);
    private async Task LeaveAsync(string path, CancellationToken cancellationToken)
    {
        await SendAsync(HttpMethod.Delete, path, null, cancellationToken);
        app.Settings.Update(settings => settings with { Circle = 0 });
        await RefreshAsync(cancellationToken);
    }
    public async Task SaveMemberAsync(long? id, MemberInput input, CancellationToken cancellationToken = default)
    {
        await SendAsync(id is null ? HttpMethod.Post : HttpMethod.Put, Here(id is { } known ? "members/" + Text(known) : "members"), input, cancellationToken);
        await RefreshAsync(cancellationToken);
    }
    public async Task RemoveMemberAsync(long id, CancellationToken cancellationToken = default)
    {
        await SendAsync(HttpMethod.Delete, Here("members/" + Text(id)), null, cancellationToken);
        await RefreshAsync(cancellationToken);
    }
    public Question<List<Invitation>> Invitations() => new(Here("invites"));
    /// <param name="member">Whose account it becomes; null for somebody new.</param>
    public Task<Invitation> InviteAsync(Role role, long? member, CancellationToken cancellationToken = default) => SendAsync<Invitation>(HttpMethod.Post, Here("invites"), new { role, memberId = member }, cancellationToken);
    public Task RevokeAsync(long invitation, CancellationToken cancellationToken = default) => SendAsync(HttpMethod.Delete, Here("invites/" + Text(invitation)), null, cancellationToken);
    /// <summary>The address under which another calendar reads the events.</summary>
    public async Task<string> FeedAsync(CancellationToken cancellationToken = default) => (await SendAsync<Feed>(HttpMethod.Post, Here("feed"), new { renew = false }, cancellationToken)).Url;
    public Task EndFeedAsync(CancellationToken cancellationToken = default) => SendAsync(HttpMethod.Delete, Here("feed"), null, cancellationToken);
    private sealed record Feed(string Url);

    /// <summary>The key in a link somebody was sent; null when there is none in it.</summary>
    public static Guid? KeyOf(string link) => Guid.TryParse(link.Trim().TrimEnd('/').Split('/')[^1].Split('?', '#')[0], out var key) ? key : null;
    public Task<InvitationLook> LookAsync(Guid key, CancellationToken cancellationToken = default) => SendAsync<InvitationLook>(HttpMethod.Get, "invites/" + key.ToString("D"), null, cancellationToken);
    public async Task JoinAsync(Guid key, CancellationToken cancellationToken = default)
    {
        var joined = await SendAsync<Circle>(HttpMethod.Post, $"invites/{key:D}/join", null, cancellationToken);
        await ChooseAsync(joined.Id, cancellationToken);
    }

    // for the reminders: every circle, whichever is shown
    internal Task<List<Occurrence>> EventsOfAsync(long circle, DateOnly from, DateOnly to, CancellationToken cancellationToken) => SendAsync<List<Occurrence>>(HttpMethod.Get, $"circles/{Text(circle)}/events?from={Text(from)}&to={Text(to)}", null, cancellationToken);
    internal Task<List<ListItem>> TasksOfAsync(long circle, DateOnly to, CancellationToken cancellationToken) => SendAsync<List<ListItem>>(HttpMethod.Get, $"circles/{Text(circle)}/tasks?mine=true&to={Text(to)}", null, cancellationToken);
    internal Task<Circle> DetailOfAsync(long circle, CancellationToken cancellationToken) => SendAsync<Circle>(HttpMethod.Get, "circles/" + Text(circle), null, cancellationToken);
    internal Task<PostPage> NewestPostsOfAsync(long circle, CancellationToken cancellationToken) => SendAsync<PostPage>(HttpMethod.Get, $"circles/{Text(circle)}/posts?limit=5", null, cancellationToken);

    public void Dispose()
    {
        _listening?.Cancel();
        _listening?.Dispose();
        _listening = null;
    }
}
