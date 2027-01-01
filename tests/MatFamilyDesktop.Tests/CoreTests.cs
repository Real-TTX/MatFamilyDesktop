using System.Text.Json;
using MatFamilyDesktop.Core.Business;
using MatFamilyDesktop.Core.Models;
using MatFamilyDesktop.Core.Server;

namespace MatFamilyDesktop.Tests;

public sealed class CoreTests : IDisposable
{
    private readonly TestPlace _place = new();
    public void Dispose() => _place.Dispose();

    [Fact]
    public async Task Connecting_shows_the_code_and_the_next_start_knows_the_family_without_a_server()
    {
        DeviceStart? shown = null;
        using (var app = _place.Start())
        {
            Assert.False(app.IsConnected);
            var connecting = app.ConnectAsync(" family.example.com/ ", FamilyHost.Own, start => shown = start, default);
            await TestPlace.Until(() => _place.Server.Asked.Any(item => item.Path == "device/poll"));
            Assert.Equal("BERG-2026", shown!.UserCode);
            Assert.False(connecting.IsCompleted);
            _place.Server.Confirm();
            await connecting;
            Assert.Equal((FakeFamily.Address, "Anna Berg"), (app.Settings.Read().Server, app.Settings.Read().AccountName));
            await TestPlace.Until(() => app.Family.Circle?.Name == "Familie Berg");
            Assert.Equal(4, (await app.Family.AskAsync(app.Family.Home())).Now.Count);
            await app.Family.StopAsync();
        }
        _place.Server.IsAway = true;
        using var again = _place.Start();
        again.Family.Start();
        Assert.True(again.IsConnected);
        Assert.Equal("Familie Berg", again.Family.Circle?.Name);
        Assert.Equal(4, again.Family.Kept(again.Family.Home())!.Now.Count);
        await TestPlace.Until(() => again.Family.State == FamilyState.Away);
        Assert.NotNull(again.Family.LastAnswer);
        await Assert.ThrowsAsync<HttpRequestException>(() => again.Family.CheckAsync(301, true));
        await again.Family.StopAsync();
    }

    [Fact]
    public async Task In_MatCloud_the_family_is_the_same_and_the_sign_in_is_the_one_of_MatCloud()
    {
        using var app = _place.Start();
        _place.Server.KnowsMatFamily = false;
        var unknown = await Assert.ThrowsAsync<FamilyException>(() => app.ConnectAsync("matcloud.info", FamilyHost.Cloud, _ => { }, default));
        Assert.Contains("MatCloud", unknown.Message);
        _place.Server.KnowsMatFamily = true;
        _place.Server.IsDenied = true;
        await Assert.ThrowsAsync<FamilyException>(() => app.ConnectAsync("matcloud.info", FamilyHost.Cloud, _ => { }, default));
        _place.Server.IsDenied = false;
        Assert.False(app.IsConnected);

        _place.Server.Confirm();
        DeviceStart? shown = null;
        await app.ConnectAsync("matcloud.info", FamilyHost.Cloud, start => shown = start, default);
        Assert.Equal("BERG-2026", shown!.UserCode);
        Assert.Equal((FamilyClient.CloudAddress, FamilyHost.Cloud, "Anna Berg"), (app.Settings.Read().Server, app.Settings.Read().Host, app.Settings.Read().AccountName));
        await TestPlace.Until(() => app.Family.Circle?.Name == "Familie Berg");
        await app.DisconnectAsync(default);
        Assert.Contains(_place.Server.Asked, item => item.Path == "devices/logout");
        Assert.DoesNotContain(_place.Server.Asked, item => item.Path.StartsWith("device/", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Disconnecting_leaves_nothing_here_and_a_key_that_was_withdrawn_is_noticed()
    {
        using var app = await _place.ConnectAsync();
        await app.Family.AskAsync(app.Family.Lists());
        _place.Server.IsSignedOut = true;
        await Assert.ThrowsAsync<FamilyException>(() => app.Family.AskAsync(app.Family.Lists()));
        Assert.Equal(FamilyState.SignedOut, app.Family.State);
        await app.DisconnectAsync(default);
        Assert.False(app.IsConnected);
        Assert.Equal(FamilyState.NotConnected, app.Family.State);
        Assert.Empty(app.Settings.Read().Server);
        Assert.False(Directory.Exists(Path.Combine(app.Paths.DataFolder, "kept")) && Directory.EnumerateFiles(Path.Combine(app.Paths.DataFolder, "kept")).Any());
    }

    [Fact]
    public async Task What_somebody_else_changes_is_heard_and_an_answer_is_shown_only_when_it_is_new()
    {
        using var app = await _place.ConnectAsync();
        List<int> shown = [];
        await app.Family.ShowAsync(app.Family.List(31), list => shown.Add(list.Items.Count), default);
        await app.Family.ShowAsync(app.Family.List(31), list => shown.Add(list.Items.Count), default);
        Assert.Equal([6, 6], shown);
        var heard = 0;
        app.Family.ChangedElsewhere += () => Interlocked.Increment(ref heard);
        await TestPlace.Until(() => _place.Server.Asked.Any(item => item.Path == "live"));
        _place.Server.Items.RemoveAll(item => item.Id == 301);
        await TestPlace.Until(() =>
        {
            _place.Server.Tell();
            return heard > 0;
        });
        await app.Family.ShowAsync(app.Family.List(31), list => shown.Add(list.Items.Count), default);
        // The kept one at once, then the new one.
        Assert.Equal([6, 6, 6, 5], shown);
        await app.Family.StopAsync();
    }

    [Fact]
    public async Task What_is_sent_is_what_the_server_reads()
    {
        using var app = await _place.ConnectAsync();
        await app.Family.SaveEventAsync(102, new EventInput("Training", FakeFamily.Today, new TimeOnly(17, 30), FakeFamily.Today, null, "", "", "FREQ=WEEKLY;BYDAY=TU", false, 30, [14]), FakeFamily.Today, SeriesScope.Following);
        await app.Family.DeleteEventAsync(102, FakeFamily.Today, SeriesScope.One);
        await app.Family.SaveRecipeAsync(null, new RecipeInput("Kuchen", "2 Eier", "Backen", 4, null, "", true), new Picture("k.jpg", TestPictures.Make(3, 40, 30)), false);
        await app.Family.StopAsync();
        var sent = _place.Server.Asked;
        var body = JsonDocument.Parse(sent.Single(item => item.Method == "PUT").Body).RootElement;
        Assert.Equal(("17:30", "2026-12-29", "following"), (body.GetProperty("startTime").GetString(), body.GetProperty("date").GetString(), body.GetProperty("scope").GetString()));
        Assert.Equal(JsonValueKind.Null, body.GetProperty("endTime").ValueKind);
        Assert.Contains(sent, item => item is { Method: "DELETE", Path: "circles/1/events/102?date=2026-12-29&scope=one" });
        var form = sent.Single(item => item is { Method: "POST", Path: "circles/1/recipes" }).Body;
        Assert.Contains("name=name", form);
        Assert.Contains("image/jpeg", form);
    }

    [Fact]
    public async Task Reminders_come_once_at_their_time_and_posts_of_the_others_are_told()
    {
        using var app = await _place.ConnectAsync();
        var reminders = new Reminders(app);
        // 9:12: the appointment of Mia at 10:30 is not Anna's; everybody goes to dinner, but without a reminder.
        Assert.Empty(await reminders.LookAsync(default));
        _place.Server.Events.Add(new EventDetail(201, "Bäcker anrufen", FakeFamily.Today, new TimeOnly(10, 0), FakeFamily.Today, new TimeOnly(10, 15), null, null, null, null, false, 30, [11], true));
        _place.Server.Posts.Insert(0, new Post(90, 12, "Jonas Berg", "#1d6fb8", "Bin gleich da.", _place.Time.Now, [], 0, false, [], false));
        reminders.Forget();
        Assert.Equal([("Jonas Berg", "Bin gleich da.", NotePlace.Board)], (await reminders.LookAsync(default)).Select(note => (note.Title, note.Text, note.Place)));
        _place.Time.Now = _place.Time.Now.AddMinutes(20);
        Assert.Equal(["Bäcker anrufen"], (await reminders.LookAsync(default)).Select(note => note.Title));
        Assert.Empty(await reminders.LookAsync(default));
        // A computer that was asleep does not say what is long over.
        _place.Server.Events.Add(new EventDetail(202, "Zu spät", FakeFamily.Today, new TimeOnly(9, 40), FakeFamily.Today, null, null, null, null, null, false, 0, [11], true));
        _place.Time.Now = _place.Time.Now.AddHours(2);
        reminders.Forget();
        Assert.Empty(await reminders.LookAsync(default));
        app.Settings.Update(settings => settings with { TellsPosts = false, TellsReminders = false });
        _place.Server.Posts.Insert(0, new Post(91, 12, "Jonas Berg", "#1d6fb8", "Noch etwas.", _place.Time.Now, [], 0, false, [], false));
        reminders.Forget();
        Assert.Empty(await reminders.LookAsync(default));
        await app.Family.StopAsync();
    }

    [Fact]
    public void Somebody_reading_the_settings_does_not_keep_them_from_being_written()
    {
        using var app = _place.Start();
        app.Settings.Update(settings => settings with { Theme = "dark" });
        var reader = new FileStream(app.Paths.SettingsFile, FileMode.Open, FileAccess.Read, FileShare.Read);
        // A thread of its own: those of the pool are busy with the other tests.
        var closing = new Thread(() => { Thread.Sleep(120); reader.Dispose(); });
        closing.Start();
        app.Settings.Update(settings => settings with { Theme = "light" });
        closing.Join();
        Assert.Contains("light", File.ReadAllText(app.Paths.SettingsFile));
    }

    [Theory]
    [InlineData("FREQ=DAILY"), InlineData("FREQ=WEEKLY;INTERVAL=2;BYDAY=MO,TH"), InlineData("FREQ=MONTHLY;X-BYWEEKDAY=1;UNTIL=20271231"), InlineData("FREQ=YEARLY")]
    public void A_rule_is_written_as_it_was_read(string text) => Assert.Equal(text, Rule.Parse(text)!.Text);

    [Theory]
    [InlineData(null), InlineData(""), InlineData("FREQ=HOURLY"), InlineData("FREQ=DAILY;COUNT=3"), InlineData("nonsense")]
    public void What_the_form_cannot_show_is_no_rule(string? text) => Assert.Null(Rule.Parse(text));

    [Theory]
    [InlineData("family.example.com", "https://family.example.com"), InlineData(" http://nas:7140/ ", "http://nas:7140"), InlineData("https://example.com/family/", "https://example.com/family")]
    public void An_address_is_completed(string typed, string address) => Assert.Equal(address, FamilyClient.Normalize(typed));

    [Theory]
    [InlineData(""), InlineData("ftp://example.com"), InlineData("https://")]
    public void What_is_no_address_is_said(string typed) => Assert.Throws<ArgumentException>(() => FamilyClient.Normalize(typed));

    [Theory]
    [InlineData("https://family.example.com/Join/0d1c8f0e-7f1b-4a5c-9a57-2f8a6b1c3d4e", true), InlineData("0d1c8f0e-7f1b-4a5c-9a57-2f8a6b1c3d4e", true), InlineData("https://family.example.com/Join", false)]
    public void The_key_is_found_in_the_link(string link, bool isOne) => Assert.Equal(isOne, Family.KeyOf(link) is not null);
}
