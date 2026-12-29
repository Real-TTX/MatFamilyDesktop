using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using MatFamilyDesktop.Core.Models;
using MatFamilyDesktop.Core.Server;

namespace MatFamilyDesktop.Tests;

/// <summary>A small MatFamily in memory with the family Berg. It answers as docs/APP-API.md of MatFamily says and remembers what it was asked.</summary>
internal sealed class FakeFamily : HttpMessageHandler
{
    public const string Address = "https://family.example.com";
    /// <summary>A Tuesday; the tests set the clock to it.</summary>
    public static readonly DateOnly Today = new(2026, 12, 29);
    private static readonly DateTimeOffset Now = new(2026, 12, 29, 9, 12, 0, TimeSpan.FromHours(1));

    private readonly Lock _gate = new();
    private readonly List<(string Method, string Path, string Body)> _asked = [];
    private readonly List<LiveContent> _lines = [];
    private long _next = 1000;
    private bool _isConfirmed;

    public bool IsAway { get; set; }
    public bool IsSignedOut { get; set; }
    /// <summary>False: a MatCloud from before MatFamily.</summary>
    public bool KnowsMatFamily { get; set; } = true;
    /// <summary>The person says no in the browser.</summary>
    public bool IsDenied { get; set; }
    /// <summary>The next change is refused with this sentence at this field.</summary>
    public (string Field, string Message)? Refuses { get; set; }

    public List<Circle> Circles { get; } =
    [
        new(1, "Familie Berg", "#b0506e", Role.Admin, 11,
        [
            new Member(11, "Anna Berg", "AB", "#b0506e", Role.Admin, new DateOnly(1986, 4, 12), true, true), new Member(12, "Jonas Berg", "JB", "#1d6fb8", Role.Adult, new DateOnly(1984, 9, 3), true, false),
            new Member(13, "Mia", "M", "#b45309", Role.Child, new DateOnly(2015, 12, 31), false, false), new Member(14, "Ben", "B", "#2e7d4f", Role.Child, new DateOnly(2019, 6, 20), false, false)
        ]),
        new(2, "Großeltern", "#0f7a80", Role.Guest, 21, [new Member(20, "Oma Ilse", "OI", "#0f7a80", Role.Admin, null, true, false), new Member(21, "Anna Berg", "AB", "#b0506e", Role.Guest, null, true, true)])
    ];

    public List<EventDetail> Events { get; } =
    [
        Event(101, "Zahnarzt Mia", Today, "10:30", "11:15", [13], "Praxis Dr. Lang", 60), Event(102, "Schwimmtraining", new DateOnly(2026, 11, 3), "17:00", "18:00", [14], "Hallenbad", 30, "FREQ=WEEKLY;BYDAY=TU"),
        Event(103, "Abendessen bei Oma", Today, "18:30", "21:00", []), Event(104, "Silvester bei den Nachbarn", Today.AddDays(2), "19:00", "23:59", [11, 12], "Lindenweg 4", 1440),
        Event(105, "Winterferien", new DateOnly(2026, 12, 23), null, null, [13, 14], end: new DateOnly(2027, 1, 6)), Event(106, "Elternabend", Today.AddDays(14), "19:30", "21:00", [11], "Grundschule, Raum 12", 120)
    ];

    public List<FamilyList> Lists { get; } = [new(31, "Wocheneinkauf", ListKind.Shopping, "#2e7d4f", 0, 0), new(32, "Haushalt", ListKind.Tasks, "#1d6fb8", 0, 0), new(33, "Skiurlaub packen", ListKind.Other, "#7a4fc0", 0, 0)];

    public List<ListItem> Items { get; } =
    [
        Item(301, 31, "Äpfel", "1 kg", 1, "Obst & Gemüse"), Item(302, 31, "Karotten", "500 g", 1, "Obst & Gemüse"), Item(303, 31, "Milch", "2 l", 3, "Kühlregal"), Item(304, 31, "Butter", null, 3, "Kühlregal"),
        Item(305, 31, "Spaghetti", "500 g", 5, "Vorräte"), Item(306, 31, "Brot", null, 2, "Bäcker") with { Done = true, DoneAt = Now },
        Item(311, 32, "Müll rausbringen", null, 0, null) with { Assignee = 13, Due = Today, DueTime = new TimeOnly(18, 0), Rule = "FREQ=WEEKLY;BYDAY=TU", RuleText = "Jede Woche am Dienstag" },
        Item(312, 32, "Auto zur Inspektion anmelden", null, 0, null) with { Assignee = 12, Due = Today.AddDays(-2) }, Item(313, 32, "Fahrrad reparieren", null, 0, null), Item(321, 33, "Skihelme", null, 0, null)
    ];

    public List<RecipeDetail> Recipes { get; } =
    [
        new(41, "Kürbissuppe", 4, 35, true, 501, "1 kg Hokkaido\n400 ml Kokosmilch\n1 Stück Ingwer", "Kürbis würfeln und anbraten.\nMit Brühe aufgießen und 20 Minuten kochen.\nPürieren und mit Kokosmilch abschmecken.", "https://example.com/kuerbissuppe", 4, []),
        new(42, "Spaghetti Bolognese", 4, 45, false, null, "500 g Spaghetti\n400 g Hackfleisch\n1 Dose Tomaten", "Hackfleisch anbraten.\nTomaten dazu und köcheln lassen.", null, 4, []), new(43, "Pfannkuchen", 4, 20, true, null, "250 g Mehl\n500 ml Milch\n3 Eier", "Alles verrühren.\nPortionsweise ausbacken.", null, 4, []),
        new(44, "Ofengemüse mit Feta", 2, 40, false, 502, "2 Paprika\n1 Zucchini\n200 g Feta", "Gemüse schneiden.\nMit Feta 30 Minuten backen.", null, 2, [])
    ];

    public List<Meal> Meals { get; } =
    [
        new(51, Today, MealKind.Lunch, "Reste von gestern", null, "Reste von gestern"), new(52, Today, MealKind.Dinner, "", 41, "Kürbissuppe"), new(53, Today.AddDays(1), MealKind.Dinner, "mit viel Käse", 42, "Spaghetti Bolognese"),
        new(54, Today.AddDays(-1), MealKind.Breakfast, "", 43, "Pfannkuchen"), new(55, Today.AddDays(2), MealKind.Dinner, "Raclette", null, "Raclette")
    ];

    public List<Post> Posts { get; } =
    [
        new(62, 12, "Jonas Berg", "#1d6fb8", "Der Baum steht! Danke an alle Helfer.", Now.AddHours(-1), [new Photo(511, 1600, 1067), new Photo(512, 1200, 1200), new Photo(513, 1067, 1600)], 2, true, [new Comment(71, 11, "Anna Berg", "Er ist wunderschön geworden.", Now.AddMinutes(-40), true)], true),
        new(61, 11, "Anna Berg", "#b0506e", "Wer hat den Schlüssel vom Gartenhaus gesehen?", Now.AddDays(-1), [], 0, false, [], true)
    ];

    public List<Invitation> Invitations { get; } = [new(81, Address + "/Join/0d1c8f0e-7f1b-4a5c-9a57-2f8a6b1c3d4e", Role.Adult, null, Now.AddDays(6))];

    public IReadOnlyList<(string Method, string Path, string Body)> Asked { get { lock (_gate) return [.. _asked]; } }
    public void Confirm() => _isConfirmed = true;
    /// <summary>Somebody else has changed something: everybody who listens hears it.</summary>
    public void Tell() { lock (_gate) foreach (var line in _lines) line.Say("event: changed\ndata: {}\n\n"); }

    private static EventDetail Event(long id, string title, DateOnly day, string? from, string? to, long[] members, string? place = null, int? reminder = null, string? rule = null, DateOnly? end = null) =>
        new(id, title, day, from is null ? null : TimeOnly.Parse(from), end ?? day, to is null ? null : TimeOnly.Parse(to), place, null, rule, rule is null ? null : "Jede Woche am Dienstag", false, reminder, members, true);

    private static ListItem Item(long id, long list, string text, string? quantity, int aisle, string? aisleName) => new(id, list, text, quantity, aisle, aisleName, null, null, null, null, null, null, false, null);

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var body = request.Content is null ? "" : Encoding.UTF8.GetString(await request.Content.ReadAsByteArrayAsync(cancellationToken));
        var url = request.RequestUri!;
        var isCloud = url.AbsolutePath.StartsWith("/api/v1/", StringComparison.Ordinal);
        if (isCloud && !request.Headers.Contains("X-MatCloud-Protocol")) return Problem(HttpStatusCode.BadRequest, "protocol", "");
        var path = url.AbsolutePath[(url.AbsolutePath.StartsWith("/api/v1/family/", StringComparison.Ordinal) ? "/api/v1/family/" : isCloud ? "/api/v1/" : "/api/apps/v1/").Length..];
        lock (_gate)
        {
            _asked.Add((request.Method.Method, path + url.Query, body));
            if (IsAway) throw new HttpRequestException("away");
            if (IsSignedOut && !path.StartsWith("device", StringComparison.Ordinal)) return Problem(HttpStatusCode.Unauthorized, "unauthorized", "Bitte melde dich an.");
            if (request.Method != HttpMethod.Get && Refuses is { } refusal && path.StartsWith("circles", StringComparison.Ordinal))
            {
                Refuses = null;
                return Problem(HttpStatusCode.BadRequest, "invalid", refusal.Message, refusal.Field);
            }
            if (path == "live")
            {
                var line = new LiveContent();
                _lines.Add(line);
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = line };
            }
            if (path.StartsWith("photos/", StringComparison.Ordinal)) return new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(TestPictures.Make(long.Parse(path[7..]))) };
            var query = url.Query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries).Select(pair => pair.Split('=')).ToDictionary(pair => pair[0], pair => pair[1]);
            return Answer(request.Method.Method, path.Split('/'), query, request.Content is MultipartFormDataContent || body.Length == 0 ? default : JsonSerializer.Deserialize<JsonElement>(body), body);
        }
    }

    private HttpResponseMessage Answer(string method, string[] path, Dictionary<string, string> query, JsonElement input, string body) => (method, path) switch
    {
        ("POST", ["device", "start"]) => Json(new { deviceCode = "code-1", userCode = "BERG-2026", verificationUrl = Address + "/Device?code=BERG-2026", interval = 1, expiresIn = 600 }),
        ("POST", ["device", "poll"]) => _isConfirmed ? Json(new { token = "mfa_test", accountName = "Anna Berg" }) : Problem(HttpStatusCode.PreconditionRequired, "authorization_pending", ""),
        // The sign-in of MatCloud, whose app MatFamily is.
        ("POST", ["devices", "link"]) when !KnowsMatFamily || Text(input, "app") != "family" => new HttpResponseMessage(HttpStatusCode.UnprocessableEntity) { Content = new StringContent("""{"message":"Diese Anwendung gibt es nicht.","field":"app"}""", Encoding.UTF8, "application/json") },
        ("POST", ["devices", "link"]) => Json(new { code = "BERG-2026", verificationUrl = Address + "/link?code=BERG-2026", pollToken = "poll-1", expiresInSeconds = 600, intervalSeconds = 1 }),
        ("POST", ["devices", "link", "poll"]) when IsDenied => Json(new { state = "Denied" }),
        ("POST", ["devices", "link", "poll"]) => _isConfirmed ? Json(new { state = "Approved", login = new { token = "mct_test", deviceId = 7, account = new { userName = "anna@example.com", displayName = "Anna Berg" } } }) : Json(new { state = "Pending" }),
        ("POST", ["devices", "logout"]) => new HttpResponseMessage(HttpStatusCode.NoContent),
        ("POST", ["device", "logout"]) => new HttpResponseMessage(HttpStatusCode.NoContent),
        ("GET", ["me"]) => Json(new Me(new Person(7, "Anna Berg", "anna@example.com", "de", "Europe/Berlin"), [.. Circles.Select(circle => new CircleEntry(circle.Id, circle.Name, circle.Color, circle.Role, circle.Members.Count))], Circles.FirstOrDefault()?.Id,
            ["#b0506e", "#c2362b", "#b45309", "#2e7d4f", "#0f7a80", "#1d6fb8", "#7a4fc0", "#a13d9c"], [new Aisle(1, "Obst & Gemüse"), new Aisle(2, "Bäcker"), new Aisle(3, "Kühlregal"), new Aisle(5, "Vorräte")], ["calendar", "lists", "recipes", "board", "live"])),
        ("POST", ["circles"]) => Add(Circles, new Circle(++_next, Text(input, "name"), Text(input, "color"), Role.Admin, _next + 1, [new Member(++_next, "Anna Berg", "AB", "#b0506e", Role.Admin, null, true, true)])),
        ("GET", ["invites", _]) => Json(new InvitationLook("Familie Sommer", "Lena Sommer", false, 3)),
        ("POST", ["invites", _, "join"]) => Add(Circles, new Circle(3, "Familie Sommer", "#c2362b", Role.Adult, 31, [new Member(31, "Anna Berg", "AB", "#b0506e", Role.Adult, null, true, true)])),
        (_, ["circles", var id, .. var rest]) when Circles.Find(circle => circle.Id == long.Parse(id)) is { } circle => InCircle(circle, method, rest, query, input, body),
        _ => Problem(HttpStatusCode.NotFound, "not_found", "")
    };

    private HttpResponseMessage InCircle(Circle circle, string method, string[] path, Dictionary<string, string> query, JsonElement input, string body)
    {
        // Only the first circle has something in it.
        var isFull = circle.Id == 1;
        switch (method, path)
        {
            case ("GET", []): return Json(circle);
            case ("POST", ["select"]): return new HttpResponseMessage(HttpStatusCode.NoContent);
            case ("DELETE", ["members", var id]) when long.Parse(id) == circle.MemberId: Circles.Remove(circle); return new HttpResponseMessage(HttpStatusCode.NoContent);
            case ("DELETE", []): Circles.Remove(circle); return new HttpResponseMessage(HttpStatusCode.NoContent);
            case ("GET", ["home"]): return Json(isFull ? new Home(Today, On(Today, Today), [.. On(Today.AddDays(1), Today.AddDays(7)).Where(time => time.Start > Today)], [.. Items.Where(item => !item.Done && item.Due <= Today)], Counted(), [.. Meals.Where(meal => meal.Date == Today)], [.. Posts.Take(2)]) : new Home(Today, [], [], [], [], [], []));
            case ("GET", ["events"]): return Json(isFull ? On(Day(query["from"]), Day(query["to"])) : []);
            case ("GET", ["events", var id]): return Json(Events.Find(item => item.Id == long.Parse(id))!);
            case ("POST", ["events"]): return Add(Events, Event(++_next, Text(input, "title"), Day(Text(input, "start")), Maybe(input, "startTime"), Maybe(input, "endTime"), []));
            case ("PUT", ["events", var id]): return Json(Events.Find(item => item.Id == long.Parse(id))!);
            case ("DELETE", ["events", var id]): return Remove(Events, item => item.Id == long.Parse(id));
            case ("GET", ["lists"]): return Json(isFull ? Counted() : []);
            case ("GET", ["lists", var id]) when Counted().Find(list => list.Id == long.Parse(id)) is { } list: return Json(Detail(list));
            case ("POST", ["lists"]): Lists.Add(new FamilyList(++_next, Text(input, "name"), Enum.Parse<ListKind>(Text(input, "kind"), true), Text(input, "color"), 0, 0)); return Json(Detail(Lists[^1]));
            case ("POST", ["lists", var id, "items"]):
                foreach (var line in Text(input, "text").Split('\n', StringSplitOptions.RemoveEmptyEntries)) Items.Add(Item(++_next, long.Parse(id), line, null, 5, "Vorräte"));
                return Json(Detail(Counted().Find(list => list.Id == long.Parse(id))!));
            case ("POST", ["lists", var id, "clear"]): Items.RemoveAll(item => item.ListId == long.Parse(id) && item.Done); return Json(Detail(Counted().Find(list => list.Id == long.Parse(id))!));
            case ("POST", ["items", var id, "check"]):
                var at = Items.FindIndex(item => item.Id == long.Parse(id));
                Items[at] = Items[at] with { Done = input.GetProperty("done").GetBoolean(), DoneAt = Now };
                return Json(Items[at]);
            case ("PUT", ["items", var id]): return Json(Items.Find(item => item.Id == long.Parse(id))!);
            case ("DELETE", ["items", var id]): return Remove(Items, item => item.Id == long.Parse(id));
            case ("GET", ["tasks"]): return Json(isFull ? Items.Where(item => item is { Done: false, Due: not null } && item.Due <= Day(query["to"])).ToList() : []);
            case ("GET", ["recipes"]): return Json(isFull ? Recipes.Select(recipe => new Recipe(recipe.Id, recipe.Name, recipe.Servings, recipe.Minutes, recipe.Favorite, recipe.Photo)).ToList() : []);
            case ("GET", ["recipes", var id]) when Recipes.Find(recipe => recipe.Id == long.Parse(id)) is { } recipe:
                var servings = query.TryGetValue("servings", out var many) ? int.Parse(many) : recipe.Servings;
                return Json(recipe with { For = servings, Lines = [.. recipe.Ingredients.Split('\n').Select(line => servings == recipe.Servings ? line : $"{servings}/{recipe.Servings} × {line}")] });
            case ("POST" or "PUT", ["recipes", .. _]) when path.Length < 3: return Json(Recipes[0]);
            case ("GET", ["meals"]): return Json(isFull ? Meals.Where(meal => meal.Date >= Day(query["from"]) && meal.Date <= Day(query["to"])).ToList() : []);
            case ("GET", ["meals", "needs"]): return Json(new[] { "1 kg Hokkaido", "400 ml Kokosmilch", "500 g Spaghetti", "400 g Hackfleisch" });
            case ("POST", ["meals"]): return Add(Meals, new Meal(++_next, Day(Text(input, "date")), Enum.Parse<MealKind>(Text(input, "kind"), true), Text(input, "text"), null, Text(input, "text")));
            case ("PUT", ["meals", var id]): return Json(Meals.Find(meal => meal.Id == long.Parse(id))!);
            case ("POST", ["shop"]): return Json(Detail(Counted()[0]));
            case ("GET", ["posts"]): return Json(new PostPage(isFull && !query.ContainsKey("before") ? Posts : [], false));
            case ("POST", ["posts"]): Posts.Insert(0, new Post(++_next, 11, "Anna Berg", "#b0506e", body.Contains("Hallo zusammen", StringComparison.Ordinal) ? "Hallo zusammen" : "", Now, [], 0, false, [], true)); return Json(Posts[0]);
            case ("POST", ["posts", var id, "like"]): return Change(long.Parse(id), post => post with { Liked = input.GetProperty("on").GetBoolean(), Likes = post.Likes + (input.GetProperty("on").GetBoolean() ? 1 : -1) });
            case ("POST", ["posts", var id, "comments"]): return Change(long.Parse(id), post => post with { Comments = [.. post.Comments, new Comment(++_next, 11, "Anna Berg", Text(input, "text"), Now, true)] });
            case ("DELETE", ["posts", var id]): return Remove(Posts, post => post.Id == long.Parse(id));
            case ("GET", ["invites"]): return Json(Invitations);
            case ("POST", ["invites"]): return Add(Invitations, new Invitation(++_next, Address + "/Join/" + Guid.NewGuid(), Enum.Parse<Role>(Text(input, "role"), true), null, Now.AddDays(7)));
            case ("DELETE", ["invites", var id]): return Remove(Invitations, one => one.Id == long.Parse(id));
            case ("POST", ["feed"]): return Json(new { url = Address + "/calendar/3f5e8a52-0000-4000-8000-1c2d3e4f5a6b.ics" });
            case ("POST" or "PUT", ["members", .. _]): return new HttpResponseMessage(HttpStatusCode.NoContent);
            case ("DELETE", _): return new HttpResponseMessage(HttpStatusCode.NoContent);
            case ("POST" or "PUT", _): return new HttpResponseMessage(HttpStatusCode.NoContent);
            default: return Problem(HttpStatusCode.NotFound, "not_found", "Das gibt es nicht mehr.");
        }
    }

    /// <summary>The times of the events in these days; of the series only the weekly one.</summary>
    private List<Occurrence> On(DateOnly from, DateOnly to)
    {
        List<Occurrence> times = [];
        foreach (var item in Events)
            for (var day = item.Start; day <= to; day = day.AddDays(7))
            {
                var end = day.AddDays(item.End.DayNumber - item.Start.DayNumber);
                if (end >= from) times.Add(new Occurrence(item.Id, day, item.Title, day, item.StartTime, end, item.EndTime, item.Location, item.Rule is not null, false, item.Members, item.Reminder));
                if (item.Rule is null) break;
            }
        foreach (var member in Circles[0].Members)
            for (var day = from; day <= to; day = day.AddDays(1))
                if (member.Birthday is { } birthday && (birthday.Month, birthday.Day) == (day.Month, day.Day)) times.Add(new Occurrence(null, day, $"{member.Name} wird {day.Year - birthday.Year}", day, null, day, null, null, true, false, [member.Id], null));
        return [.. times.OrderBy(time => time.Start).ThenBy(time => time.StartTime)];
    }

    private List<FamilyList> Counted() => [.. Lists.Select(list => list with { Open = Items.Count(item => item.ListId == list.Id && !item.Done), Done = Items.Count(item => item.ListId == list.Id && item.Done) })];
    private ListDetail Detail(FamilyList list) => new(list, [.. Items.Where(item => item.ListId == list.Id)]);

    private HttpResponseMessage Change(long id, Func<Post, Post> change)
    {
        var at = Posts.FindIndex(post => post.Id == id);
        return Json(Posts[at] = change(Posts[at]));
    }

    private static HttpResponseMessage Add<T>(List<T> to, T item)
    {
        to.Add(item);
        return Json(item!);
    }

    private static HttpResponseMessage Remove<T>(List<T> from, Predicate<T> which)
    {
        from.RemoveAll(which);
        return new HttpResponseMessage(HttpStatusCode.NoContent);
    }

    private static DateOnly Day(string text) => DateOnly.ParseExact(text, "yyyy-MM-dd");
    private static string Text(JsonElement input, string name) => input.GetProperty(name).GetString()!;
    private static string? Maybe(JsonElement input, string name) => input.GetProperty(name).GetString();
    private static HttpResponseMessage Json(object answer) => new(HttpStatusCode.OK) { Content = new StringContent(JsonSerializer.Serialize(answer, answer.GetType(), FamilyClient.Json), Encoding.UTF8, "application/json") };
    private static HttpResponseMessage Problem(HttpStatusCode status, string error, string message, string? field = null) => new(status) { Content = new StringContent(JsonSerializer.Serialize(new { error, message, field }, FamilyClient.Json), Encoding.UTF8, "application/json") };

    /// <summary>The line that stays open.</summary>
    private sealed class LiveContent : HttpContent
    {
        private readonly System.IO.Pipelines.Pipe _pipe = new();
        public LiveContent()
        {
            Headers.ContentType = new MediaTypeHeaderValue("text/event-stream");
            Say(": hello\n\n");
        }
        public void Say(string words)
        {
            System.Buffers.BuffersExtensions.Write(_pipe.Writer, Encoding.UTF8.GetBytes(words));
            _ = _pipe.Writer.FlushAsync().AsTask();
        }
        protected override Task<Stream> CreateContentReadStreamAsync() => Task.FromResult(_pipe.Reader.AsStream());
        protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context) => throw new NotSupportedException();
        protected override bool TryComputeLength(out long length) { length = 0; return false; }
    }
}

/// <summary>Photos nobody has taken: a sky and hills in the colours of the number.</summary>
internal static class TestPictures
{
    public static byte[] Make(long number, int width = 1200, int height = 800)
    {
        using var surface = SkiaSharp.SKSurface.Create(new SkiaSharp.SKImageInfo(width, height));
        var hue = number * 47 % 360;
        using var sky = new SkiaSharp.SKPaint { Shader = SkiaSharp.SKShader.CreateLinearGradient(default, new SkiaSharp.SKPoint(0, height), [SkiaSharp.SKColor.FromHsl(hue, 55, 72), SkiaSharp.SKColor.FromHsl((hue + 40) % 360, 60, 88)], SkiaSharp.SKShaderTileMode.Clamp) };
        surface.Canvas.DrawRect(0, 0, width, height, sky);
        for (var hill = 0; hill < 3; hill++)
        {
            using var paint = new SkiaSharp.SKPaint { Color = SkiaSharp.SKColor.FromHsl((hue + 150) % 360, 30, 58 - hill * 14), IsAntialias = true };
            surface.Canvas.DrawOval(width * (0.2f + hill * 0.35f), height * (1.02f + hill * 0.05f), width * 0.5f, height * (0.45f - hill * 0.06f), paint);
        }
        using var image = surface.Snapshot();
        using var data = image.Encode(SkiaSharp.SKEncodedImageFormat.Jpeg, 85);
        return data.ToArray();
    }
}
