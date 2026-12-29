using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.VisualTree;
using MatFamilyDesktop.Core.Business;
using MatFamilyDesktop.Core.Models;
using MatFamilyDesktop.Pages;

namespace MatFamilyDesktop.Tests;

/// <summary>The whole way through the window without a screen. MATFAMILY_SHOTS = a folder for pictures of every page, MATFAMILY_SHOTS_THEME = dark.</summary>
public sealed class WindowTests
{
    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App>().UseSkia().UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });

    [Theory]
    [InlineData("de"), InlineData("en")]
    public Task Every_page_opens_and_nothing_is_cut_off(string language) => Run(language, async (place, app, window) =>
    {
        Assert.IsType<TodayPage>(window.Current);
        await Says(window, "Zahnarzt Mia", "Kürbissuppe", "Müll rausbringen");
        await Shot(window, "10-today");

        window.Go(Place.Calendar);
        await Says(window, "Zahnarzt Mia");
        await Shot(window, "11-calendar");
        window.Current!.New();
        Assert.IsType<EventPage>(window.Current);
        await Shot(window, "12-event-new");
        var series = place.Server.Events[1];
        window.Open(Place.Calendar, () => new EventPage(window, new Occurrence(series.Id, FakeFamily.Today, series.Title, FakeFamily.Today, series.StartTime, FakeFamily.Today, series.EndTime, series.Location, true, false, series.Members, 30), () => window.Go(Place.Calendar)));
        await Until(() => Boxes(window).Any(box => box.Text == series.Title));
        await Shot(window, "13-event-series");

        window.Go(Place.Lists);
        await Says(window, "Äpfel", "Kühlregal");
        await Shot(window, "20-lists");
        window.Open(Place.Lists, () => new ListPage(window, place.Server.Lists[0]));
        await Shot(window, "21-list");
        window.Open(Place.Lists, () => new ItemPage(window, place.Server.Items[0], () => { }));
        await Shot(window, "22-item");
        window.Open(Place.Lists, () => new ItemPage(window, place.Server.Items[6], () => { }));
        await Shot(window, "23-task");

        window.Go(Place.Meals);
        await Says(window, "Raclette", "Spaghetti Bolognese");
        await Shot(window, "30-meals");
        window.Open(Place.Meals, () => new MealPage(window, place.Server.Meals[2], FakeFamily.Today, null, () => { }));
        await Until(() => Boxes(window).Any(box => box.Text == "mit viel Käse"));
        await Shot(window, "31-meal");
        window.Open(Place.Meals, () => new ShopPage(window, ["1 kg Hokkaido", "400 ml Kokosmilch", "500 g Spaghetti"], () => { }));
        await Until(() => window.GetVisualDescendants().OfType<CheckBox>().Count() == 3);
        await Shot(window, "32-shop");

        window.Go(Place.Recipes);
        await Says(window, "Ofengemüse mit Feta");
        await Shot(window, "40-recipes");
        window.Open(Place.Recipes, () => new RecipePage(window, 41, () => window.Go(Place.Recipes)));
        await Says(window, "1 kg Hokkaido", "Pürieren und mit Kokosmilch abschmecken.");
        await Shot(window, "41-recipe");
        window.Open(Place.Recipes, () => new RecipeForm(window, place.Server.Recipes[0]));
        await Shot(window, "42-recipe-form");

        window.Go(Place.Board);
        await Says(window, "Der Baum steht! Danke an alle Helfer.");
        await Shot(window, "50-board");
        window.Current!.New();
        await Shot(window, "51-post");
        window.Open(Place.Board, () => new PhotoPage(window, place.Server.Posts[0], 0));
        await Shot(window, "52-photo");

        window.Go(Place.Family);
        await Says(window, "Mia", "Ben");
        await Shot(window, "60-family");
        window.Open(Place.Family, () => new MemberPage(window, app.Family.Circle!.Members[2]));
        await Shot(window, "61-member");
        window.Open(Place.Family, () => new InvitePage(window));
        await Shot(window, "62-invite");
        window.Open(Place.Family, () => new CirclePage(window, isNew: false));
        await Shot(window, "63-circle");
        window.Open(Place.Family, () => new JoinPage(window));
        await Shot(window, "64-join");

        window.Go(Place.Settings);
        foreach (var tab in Enum.GetValues<SettingsTab>())
        {
            Assert.IsType<SettingsPage>(window.Current).Choose(tab);
            await Shot(window, "70-settings-" + tab.ToString().ToLowerInvariant());
        }
        window.Go(Place.About);
        await Shot(window, "71-about");

        // The narrowest window: the menu gives way, nothing is cut off at the right.
        (window.Width, window.Height) = (window.MinWidth, window.MinHeight);
        foreach (var page in new[] { Place.Today, Place.Calendar, Place.Lists, Place.Meals, Place.Recipes, Place.Board, Place.Family })
        {
            window.Go(page);
            await Shot(window, "80-narrow-" + page.ToString().ToLowerInvariant());
        }
        window.Open(Place.Calendar, () => new EventPage(window, FakeFamily.Today));
        await Shot(window, "81-narrow-event");
    });

    [Fact]
    public Task What_is_done_in_the_window_reaches_the_server() => Run("de", async (place, app, window) =>
    {
        window.Go(Place.Lists);
        await Says(window, "Äpfel");
        var lists = Assert.IsType<ListsPage>(window.Current);
        lists.Type("6 Eier");
        lists.Add();
        await Says(window, "6 Eier");
        await PressAsync(window, "„Milch“ abhaken");
        await Until(() => place.Server.Items.Find(item => item.Id == 303)!.Done);
        await Until(() => !Texts(window).Contains("Milch"));

        // What the server refuses is said at its field, and the form stays open.
        window.Go(Place.Calendar);
        window.Current!.New();
        var form = Assert.IsType<EventPage>(window.Current);
        place.Server.Refuses = ("title", "Bitte gib einen Titel ein.");
        await PressAsync(window, "Speichern");
        await Says(window, "Bitte gib einen Titel ein.");
        Assert.Same(form, window.Current);
        Boxes(window).First(box => box.IsEffectivelyVisible).Text = "Pizza backen";
        await PressAsync(window, "Speichern");
        await Until(() => window.Current is CalendarPage);
        await Says(window, "Pizza backen");
        Assert.Contains(place.Server.Asked, item => item is { Method: "POST", Path: "circles/1/events" } && item.Body.Contains("\"startTime\":\"10:00\"", StringComparison.Ordinal));

        // Somebody else changes something: the page shows it, and a form is left alone.
        place.Server.Posts.Insert(0, new Post(99, 12, "Jonas Berg", "#1d6fb8", "Bin gleich da!", place.Time.Now, [], 0, false, [], false));
        window.Go(Place.Board);
        await Says(window, "Bin gleich da!");
        place.Server.Posts.RemoveAt(0);
        place.Server.Tell();
        await Until(() => !Texts(window).Contains("Bin gleich da!"));
    });

    [Fact]
    public Task Without_a_connection_the_last_answers_are_shown_and_it_is_said() => Run("de", async (place, app, window) =>
    {
        window.Go(Place.Lists);
        await Says(window, "Äpfel");
        window.Go(Place.Today);
        await Says(window, "Zahnarzt Mia");
        place.Server.IsAway = true;
        window.Go(Place.Lists);
        await Until(() => app.Family.State == FamilyState.Away);
        await Says(window, "Äpfel");
        await Until(() => Texts(window).Any(text => text?.StartsWith("Keine Verbindung zu MatFamily.", StringComparison.Ordinal) == true));
        await Shot(window, "90-away");
        place.Server.IsAway = false;
        await window.Current!.LoadAsync();
        await Until(() => Texts(window).All(text => text?.StartsWith("Keine Verbindung", StringComparison.Ordinal) != true));
        place.Server.IsSignedOut = true;
        await window.Current!.LoadAsync();
        await Until(() => window.Current is ConnectPage);
        await Shot(window, "91-signed-out");
    });

    [Fact]
    public Task Other_circles_and_none_at_all() => Run("de", async (place, app, window) =>
    {
        // Whoever only looks finds no button to change something.
        await app.Family.ChooseAsync(2);
        await Until(() => window.Said[0] == "Großeltern");
        window.Go(Place.Calendar);
        await Shot(window, "92-guest");
        Assert.DoesNotContain(window.GetVisualDescendants().OfType<Button>(), button => button.IsEffectivelyVisible && Name(button) == "Neuer Termin");
        window.Go(Place.Lists);
        await Says(window, "Noch keine Listen");
        await Shot(window, "93-empty");
        place.Server.Circles.Clear();
        await app.Family.RefreshAsync();
        await Until(() => window.Current is WelcomePage);
        await Shot(window, "94-welcome");
    });

    [Fact]
    public async Task The_first_start_connects_with_the_browser()
    {
        using var place = new TestPlace();
        using var session = new TestSession();
        Assert.True(await session.Dispatch(async () =>
        {
            Prepare("de");
            using var app = place.Start();
            app.Family.Start();
            var window = new MainWindow(app);
            window.Show();
            var page = Assert.IsType<ConnectPage>(window.Current);
            await Shot(window, "00-connect");
            string? opened = null;
            ConnectPage.OpenBrowser = address => opened = address;
            Assert.Equal(Core.Server.FamilyClient.CloudAddress, page.Address);
            page.Host = Core.Models.FamilyHost.Own;
            Assert.Empty(page.Address);
            page.Address = "family.example.com";
            page.Connect();
            await Until(() => opened is not null);
            Assert.Equal(FakeFamily.Address + "/Device?code=BERG-2026", opened);
            await Says(window, "BERG-2026");
            await Shot(window, "01-code");
            place.Server.Confirm();
            await Until(() => window.Current is TodayPage);
            await Says(window, "Zahnarzt Mia");
            Assert.Equal(["Familie Berg", "family.example.com"], window.Said);
            if (OperatingSystem.IsWindows())
            {
                var setup = Setup.SetupWindow.Create(MatDesktop.MatSetupMode.Setup, @"C:\Users\Anna\AppData\Local\Programs\MatFamily", null, _ => Task.CompletedTask);
                setup.Show();
                await Shot(setup, "02-setup");
                setup.Close();
            }
            window.Close();
            await app.Family.StopAsync();
            return true;
        }, CancellationToken.None));
    }

    // ---------------------------------------------------------------------------------------- helpers

    private static async Task Run(string language, Func<TestPlace, MatFamilyApp, MainWindow, Task> walk)
    {
        using var place = new TestPlace();
        using var session = new TestSession();
        // With a result, or nobody waits for the end of it.
        Assert.True(await session.Dispatch(async () =>
        {
            Prepare(language);
            _language = language;
            using var app = await place.ConnectAsync();
            var window = new MainWindow(app);
            window.Show();
            await walk(place, app, window);
            window.Close();
            await app.Family.StopAsync();
            return true;
        }, CancellationToken.None));
    }

    [ThreadStatic] private static string? _language;

    internal static void Prepare(string language)
    {
        App.UseLanguage(language);
        Words.Fixed = FakeFamily.Today.ToDateTime(new TimeOnly(9, 12));
        if (Environment.GetEnvironmentVariable("MATFAMILY_SHOTS_THEME") == "dark") Application.Current!.RequestedThemeVariant = Avalonia.Styling.ThemeVariant.Dark;
    }

    internal static async Task Shot(Window window, string name)
    {
        await Settle();
        using var frame = window.CaptureRenderedFrame();
        Assert.NotNull(frame);
        if (Environment.GetEnvironmentVariable("MATFAMILY_SHOTS") is { Length: > 0 } folder) frame.Save(Path.Combine(Directory.CreateDirectory(folder).FullName, $"{_language ?? "de"}-{name}.png"));
        // What can be pressed is there as a whole, not cut off at the right.
        var cut = window.GetVisualDescendants().OfType<Button>().Where(item => item.IsEffectivelyVisible && item.TranslatePoint(new Point(item.Bounds.Width, 0), window) is { } end && end.X > window.Bounds.Width + 0.5).Select(Name).ToList();
        Assert.True(cut.Count == 0, $"{name}: cut off at the right: {string.Join(", ", cut)}");
        // Buttons whose words do not fit.
        var short_ = window.GetVisualDescendants().OfType<Button>().Where(item => item.IsEffectivelyVisible && item.Classes.Count == 0).SelectMany(item => item.GetVisualDescendants().OfType<TextBlock>().Where(text => text.TextTrimming == Avalonia.Media.TextTrimming.None && text.TextWrapping == Avalonia.Media.TextWrapping.NoWrap && text.TextLayout.Width > text.Bounds.Width + 1)).Select(text => text.Text).ToList();
        Assert.True(short_.Count == 0, $"{name}: words that do not fit: {string.Join(", ", short_)}");
    }

    private static async Task Settle()
    {
        for (var round = 0; round < 14; round++)
        {
            await Task.Delay(20);
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        }
    }

    private static string? Name(Control control) => Avalonia.Automation.AutomationProperties.GetName(control) is { Length: > 0 } name ? name : control.GetVisualDescendants().OfType<TextBlock>().Select(text => text.Text).FirstOrDefault(text => text is { Length: > 0 });
    private static IEnumerable<TextBox> Boxes(Window window) => window.GetVisualDescendants().OfType<TextBox>();
    private static List<string?> Texts(Window window) => [.. window.GetVisualDescendants().OfType<TextBlock>().Select(item => item.Text)];
    private static Task Says(Window window, params string[] words) => Until(() => words.All(word => Texts(window).Contains(word)), () => $"missing: {string.Join(", ", words.Except(Texts(window).OfType<string>()))}");

    private static async Task PressAsync(Window window, string name)
    {
        List<Button> buttons = [];
        Button? button = null;
        await Until(() =>
        {
            buttons = [.. window.GetVisualDescendants().OfType<Button>().Where(item => item.IsEffectivelyVisible)];
            return (button = buttons.Find(item => Name(item) == name)) is not null;
        }, () => $"no button “{name}”, but {string.Join(" | ", buttons.Select(Name))}");
        button!.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
    }

    private static async Task Until(Func<bool> isSo, Func<string>? why = null)
    {
        for (var round = 0; round < 200 && !isSo(); round++)
        {
            await Task.Delay(40);
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        }
        Assert.True(isSo(), why?.Invoke());
    }
}
