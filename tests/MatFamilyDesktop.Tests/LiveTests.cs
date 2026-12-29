using MatFamilyDesktop.Core.Business;
using MatFamilyDesktop.Core.Infrastructure;
using MatFamilyDesktop.Core.Models;
using MatFamilyDesktop.Core.Server;

namespace MatFamilyDesktop.Tests;

/// <summary>
/// Everything the program asks, against a real TEST MatFamily: MATFAMILY_SERVER and MATFAMILY_TOKEN, for what another computer sees also MATFAMILY_OTHER_TOKEN
/// (MatFamily: scripts/test-token.mjs). MATFAMILY_HOST=cloud: the server is a MatCloud, the tokens those of devices of the app "family". Works in a circle of its own and deletes it afterwards.
/// </summary>
public sealed class LiveTests : IDisposable
{
    private readonly string _root = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "matfamily-client-" + Guid.NewGuid().ToString("N"))).FullName;

    public void Dispose()
    {
        for (var round = 0; ; round++)
        {
            try { Directory.Delete(_root, recursive: true); return; }
            catch (IOException) when (round < 20) { Thread.Sleep(50); }
        }
    }

    /// <summary>A computer that was connected before.</summary>
    private MatFamilyApp Computer(string name, string token)
    {
        var paths = new AppPaths(Path.Combine(_root, name)) { IsSeparate = true };
        Directory.CreateDirectory(paths.DataFolder);
        new TokenStore(paths).Save(token);
        new JsonFile<AppSettings>(paths.SettingsFile).Update(settings => settings with { Server = Environment.GetEnvironmentVariable("MATFAMILY_SERVER")!, Host = Environment.GetEnvironmentVariable("MATFAMILY_HOST") == "cloud" ? FamilyHost.Cloud : FamilyHost.Own });
        return new MatFamilyApp(paths, "0.1.0");
    }

    [LiveFact]
    public async Task Everything_the_program_does_is_understood_by_a_real_MatFamily()
    {
        using var app = Computer("one", Environment.GetEnvironmentVariable("MATFAMILY_TOKEN")!);
        var family = app.Family;
        family.Start();
        await TestPlace.Until(() => family is { State: FamilyState.Connected, Me: not null });
        var made = await family.AddCircleAsync("Live-Test", family.Colors[2]);
        await family.ChooseAsync(made.Id);
        await TestPlace.Until(() => family.Circle?.Id == made.Id);
        try
        {
            var today = (await family.AskAsync(family.Home())).Today;
            await Circle(family);
            await Events(family, today);
            var list = await Lists(family, today);
            await Kitchen(family, today, list);
            await Board(family);
            await Elsewhere(family, made.Id, list);
        }
        finally { await family.DeleteCircleAsync(); }
        Assert.NotEqual(made.Id, family.Circle?.Id);
        await family.StopAsync();
    }

    private static async Task Circle(Family family)
    {
        await family.SaveMemberAsync(null, new MemberInput("Mia", family.Colors[3], Role.Child, new DateOnly(2015, 12, 31)));
        var mia = family.Circle!.Members.Single(member => member.Name == "Mia");
        Assert.Equal((Role.Child, false, new DateOnly(2015, 12, 31)), (mia.Role, mia.HasAccount, mia.Birthday!.Value));
        await family.SaveMemberAsync(mia.Id, new MemberInput("Mia Berg", mia.Color, Role.Child, mia.Birthday));
        Assert.Contains(family.Circle!.Members, member => member.Name == "Mia Berg");
        await family.SaveCircleAsync("Live-Test 2", family.Colors[4]);
        Assert.Equal("Live-Test 2", family.Circle!.Name);

        var invitation = await family.InviteAsync(Role.Adult, null);
        var key = Family.KeyOf(invitation.Url);
        Assert.NotNull(key);
        Assert.Equal(("Live-Test 2", true), ((await family.LookAsync(key.Value)).CircleName, (await family.LookAsync(key.Value)).AlreadyMember));
        Assert.Contains(await family.AskAsync(family.Invitations()), one => one.Id == invitation.Id);
        await family.RevokeAsync(invitation.Id);
        Assert.DoesNotContain(await family.AskAsync(family.Invitations()), one => one.Id == invitation.Id);

        Assert.StartsWith("http", await family.FeedAsync());
        await family.EndFeedAsync();
    }

    private static async Task Events(Family family, DateOnly today)
    {
        var mia = family.Circle!.Members.Single(member => member.Name == "Mia Berg");
        var rule = new Rule(RuleUnit.Weekly, 1, [today.DayOfWeek]);
        var made = await family.AddEventAsync(new EventInput("Schwimmen", today, new TimeOnly(17, 0), today, new TimeOnly(18, 30), "Hallenbad", "Badekappe", rule.Text, false, 30, [mia.Id]));
        Assert.Equal((new TimeOnly(17, 0), new TimeOnly(18, 30), 30), (made.StartTime!.Value, made.EndTime!.Value, made.Reminder!.Value));
        Assert.Equal(rule.Text, Rule.Parse(made.Rule)!.Text);
        async Task<List<Occurrence>> All() => [.. (await family.AskAsync(family.Events(today, today.AddDays(28)))).Where(item => item.EventId is not null)];
        Assert.Equal(5, (await All()).Count);

        // One time, then this and what follows, then one time less.
        await family.SaveEventAsync(made.Id, new EventInput("Schwimmen", today.AddDays(8), new TimeOnly(16, 0), today.AddDays(8), new TimeOnly(17, 0), "", "", rule.Text, false, null, []), today.AddDays(7), SeriesScope.One);
        Assert.Contains(await All(), item => item.Start == today.AddDays(8) && item.StartTime == new TimeOnly(16, 0));
        await family.SaveEventAsync(made.Id, new EventInput("Tauchen", today.AddDays(14), new TimeOnly(17, 0), today.AddDays(14), new TimeOnly(18, 0), "", "", rule.Text, false, null, []), today.AddDays(14), SeriesScope.Following);
        Assert.Equal(3, (await All()).Count(item => item.Title == "Tauchen"));
        await family.DeleteEventAsync(made.Id, today, SeriesScope.One);
        Assert.Equal(4, (await All()).Count);
        await family.DeleteEventAsync(made.Id, today.AddDays(7), SeriesScope.All);
        Assert.Equal(3, (await All()).Count);

        var refused = await Assert.ThrowsAsync<FamilyException>(() => family.AddEventAsync(new EventInput("", today, null, today, null, "", "", null, false, null, [])));
        Assert.NotNull(refused.Field);
    }

    private static async Task<long> Lists(Family family, DateOnly today)
    {
        var shopping = await family.SaveListAsync(null, "Einkauf", ListKind.Shopping, family.Colors[1]);
        shopping = await family.AddItemsAsync(shopping.List.Id, "2 l Milch\nÄpfel");
        var milk = shopping.Items.Single(item => item.Text == "Milch");
        Assert.Equal("2 l", milk.Quantity);
        Assert.True((await family.CheckAsync(milk.Id, true)).Done);
        Assert.Equal(1, (await family.AskAsync(family.Lists())).Single(list => list.Id == shopping.List.Id).Done);
        Assert.Single((await family.ClearListAsync(shopping.List.Id)).Items);

        var tasks = await family.SaveListAsync(null, "Haushalt", ListKind.Tasks, family.Colors[5]);
        var bins = (await family.AddItemsAsync(tasks.List.Id, "Müll")).Items.Single();
        var saved = await family.SaveItemAsync(bins.Id, new ItemInput("Müll rausbringen", null, null, "Gelbe Tonne", family.Circle!.MemberId, today, new TimeOnly(18, 0), new Rule(RuleUnit.Weekly).Text));
        Assert.Equal((today, new TimeOnly(18, 0), "Gelbe Tonne"), (saved.Due!.Value, saved.DueTime!.Value, saved.Notes));
        Assert.Contains((await family.AskAsync(family.Home())).Tasks, item => item.Id == bins.Id);
        // Done: a task that repeats comes back a week later.
        await family.CheckAsync(bins.Id, true);
        Assert.Contains((await family.AskAsync(family.List(tasks.List.Id))).Items, item => !item.Done && item.Due == today.AddDays(7));
        await family.DeleteListAsync(tasks.List.Id);
        Assert.DoesNotContain(await family.AskAsync(family.Lists()), list => list.Id == tasks.List.Id);
        return shopping.List.Id;
    }

    private static async Task Kitchen(Family family, DateOnly today, long list)
    {
        var recipe = await family.SaveRecipeAsync(null, new RecipeInput("Pfannkuchen", "250 g Mehl\n500 ml Milch", "Rühren.\nBacken.", 4, 20, "https://example.com", false), new Picture("p.jpg", TestPictures.Make(3)), false);
        Assert.NotNull(recipe.Photo);
        Assert.NotEmpty(await family.PhotoAsync(recipe.Photo.Value));
        Assert.Contains("500 g Mehl", (await family.AskAsync(family.Recipe(recipe.Id, 8))).Lines);
        await family.FavoriteAsync(recipe.Id, true);
        recipe = await family.SaveRecipeAsync(recipe.Id, new RecipeInput("Pfannkuchen", "250 g Mehl", "Backen.", 4, null, "", true), null, true);
        Assert.Null(recipe.Photo);
        Assert.True((await family.AskAsync(family.Recipes())).Single().Favorite);

        var meal = await family.SaveMealAsync(null, new MealInput(today, MealKind.Dinner, "", recipe.Id));
        Assert.Equal("Pfannkuchen", meal.Title);
        var needs = await family.AskAsync(family.Needs(today, today));
        Assert.Equal(["250 g Mehl"], needs);
        Assert.Contains((await family.ShopAsync(list, needs)).Items, item => item is { Text: "Mehl", Quantity: "250 g" });
        await family.SaveMealAsync(meal.Id, new MealInput(today.AddDays(1), MealKind.Lunch, "Reste", null));
        Assert.Equal((today.AddDays(1), MealKind.Lunch), (await family.AskAsync(family.Meals(today, today.AddDays(6)))).Select(item => (item.Date, item.Kind)).Single());
        await family.DeleteMealAsync(meal.Id);
        await family.DeleteRecipeAsync(recipe.Id);
        Assert.Empty(await family.AskAsync(family.Recipes()));
    }

    private static async Task Board(Family family)
    {
        var post = await family.AddPostAsync("Der Baum steht!", [new Picture("a.jpg", TestPictures.Make(1)), new Picture("b.jpg", TestPictures.Make(2))]);
        Assert.Equal(2, post.Photos.Count);
        Assert.Equal(1, (await family.LikeAsync(post.Id, true)).Likes);
        var comment = (await family.CommentAsync(post.Id, "Schön!")).Comments.Single();
        await family.DeleteCommentAsync(comment.Id);
        Assert.Empty((await family.AskAsync(family.Posts())).Posts.Single().Comments);
        await family.DeletePostAsync(post.Id);
        Assert.Empty((await family.AskAsync(family.Posts())).Posts);
    }

    /// <summary>What one computer changes, the other one hears of.</summary>
    private async Task Elsewhere(Family family, long circle, long list)
    {
        if (Environment.GetEnvironmentVariable("MATFAMILY_OTHER_TOKEN") is not { Length: > 0 } token) return;
        using var other = Computer("two", token);
        other.Family.Start();
        await TestPlace.Until(() => other.Family is { State: FamilyState.Connected, Me: not null });
        await other.Family.ChooseAsync(circle);
        var heard = 0;
        family.ChangedElsewhere += () => Interlocked.Increment(ref heard);
        // The line for the changes opens a moment after the connection.
        for (var round = 0; round < 20 && heard == 0; round++)
        {
            await other.Family.AddItemsAsync(list, "Brot " + round);
            await Task.Delay(300);
        }
        Assert.True(heard > 0);
        await other.Family.StopAsync();
    }
}

/// <summary>Skipped as long as no real MatFamily is named.</summary>
public sealed class LiveFactAttribute : FactAttribute
{
    public LiveFactAttribute()
    {
        if (Environment.GetEnvironmentVariable("MATFAMILY_SERVER") is not { Length: > 0 } || Environment.GetEnvironmentVariable("MATFAMILY_TOKEN") is not { Length: > 0 }) Skip = "MATFAMILY_SERVER and MATFAMILY_TOKEN name no MatFamily";
    }
}
