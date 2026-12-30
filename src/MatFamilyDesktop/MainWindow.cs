using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using MatDesktop;
using MatFamilyDesktop.Core.Business;
using MatFamilyDesktop.Core.Models;
using MatFamilyDesktop.Pages;

namespace MatFamilyDesktop;

internal enum Place { Today, Calendar, Lists, Meals, Recipes, Board, Family, Settings, About }

/// <summary>What the pages remember while the window is open, for the circle that is shown.</summary>
internal sealed class Memory
{
    public DateOnly CalendarDay { get; set; } = Words.Today;
    public long? CalendarMember { get; set; }
    public long? List { get; set; }
    public DateOnly MealsDay { get; set; } = Words.Today;
    public string RecipeSearch { get; set; } = "";
}

/// <summary>The menu and one page beside it. Closing it leaves MatFamily next to the clock.</summary>
internal sealed class MainWindow : MatWindow
{
    /// <summary>What has to be there before a page of the family can be shown.</summary>
    private enum Gate { Connect, Wait, Welcome, Open }

    private static readonly Size Default = new(1280, 820);
    private readonly MatNav _nav = new() { AppName = App.ProductName, Version = App.ShortVersion, Channel = App.Channel };
    private readonly Dictionary<Place, MatNavItem> _items;
    private readonly ContentControl _host = new() { HorizontalContentAlignment = HorizontalAlignment.Stretch, VerticalContentAlignment = VerticalAlignment.Stretch };
    private readonly CircleSwitcher _switcher;
    private readonly ServerLine _server;
    private Place _place = Place.Today;
    private Gate? _gate;
    private long? _circle;
    private Page? _page;

    public MainWindow(MatFamilyApp core, Updater? updater = null)
    {
        (Core, Updater) = (core, updater);
        (Title, MinWidth, MinHeight) = (App.ProductName, 860, 560);
        var saved = core.Settings.Read();
        RestorePlacement(saved.Window is { } at ? new MatWindowPlacement(at.X, at.Y, at.Width, at.Height, MatWindowPlacement.ParseMode(at.Mode)) : new MatWindowPlacement(null, null, Default.Width, Default.Height), Default);
        PlacementChanged += (_, now) => core.Settings.Update(settings => settings with { Window = new WindowPlace(now.X, now.Y, now.Width, now.Height, now.Mode.ToString()) });
        UseOwnTitleBar();

        var command = OperatingSystem.IsMacOS() ? "⌘" : T("Strg+", "Ctrl+");
        _items = new()
        {
            [Place.Today] = new MatNavItem("home", T("Heute", "Today"), command + "1"),
            [Place.Calendar] = new MatNavItem("calendar", T("Kalender", "Calendar"), command + "2"),
            [Place.Lists] = new MatNavItem("list-checks", T("Listen", "Lists"), command + "3"),
            [Place.Meals] = new MatNavItem("utensils", T("Essensplan", "Meals"), command + "4"),
            [Place.Recipes] = new MatNavItem("chef", T("Rezepte", "Recipes"), command + "5"),
            [Place.Board] = new MatNavItem("message", T("Pinnwand", "Board"), command + "6"),
            [Place.Family] = new MatNavItem("users", T("Familie", "Family"), command + "7"),
            [Place.Settings] = new MatNavItem("settings", T("Einstellungen", "Settings"), command + ",")
        };
        _switcher = new CircleSwitcher(CircleMenu);
        _server = new ServerLine(() => ShowSettings(SettingsTab.Connections)) { IsFolded = saved.IsMenuFolded };
        var bar = new MatTitleBar { AppName = App.ProductName, Logo = Ui.Logo, WordMark = Ui.WordMark(), Center = _switcher };
        _nav.Items.AddRange(_items.Where(pair => pair.Key != Place.Settings).Select(pair => pair.Value));
        _nav.Settings = _items[Place.Settings];
        _nav.TitleBar = bar;
        _nav.FoldShortcut = command + "B";
        _nav.Foot = new Border { Margin = new Thickness(0, 10, 0, 8), Child = _server };
        _nav.ItemInvoked += (_, item) => Go(_items.First(pair => pair.Value == item).Key);
        _nav.AboutRequested += (_, _) => Go(Place.About);
        _nav.UpdateRequested += (_, _) => ShowSettings(SettingsTab.Updates);
        _nav.IsFolded = saved.IsMenuFolded;
        _nav.FoldChanged += (_, isFolded) =>
        {
            _server.IsFolded = isFolded;
            core.Settings.Update(settings => settings with { IsMenuFolded = isFolded });
        };

        Grid.SetColumn(_host, 1);
        var body = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), Children = { _nav, _host } };
        Grid.SetRow(body, 1);
        Content = new Grid { RowDefinitions = new RowDefinitions("Auto,*"), Children = { bar, body } };

        core.Family.Changed += OnChanged;
        core.Family.ChangedElsewhere += OnChangedElsewhere;
        if (updater is not null) updater.Changed += OnChanged;
        Closed += (_, _) =>
        {
            core.Family.Changed -= OnChanged;
            core.Family.ChangedElsewhere -= OnChangedElsewhere;
            if (updater is not null) updater.Changed -= OnChanged;
            _page?.Leave();
        };
        Go(Place.Today);
        Refresh();
    }

    public MatFamilyApp Core { get; }
    /// <summary>null in a test.</summary>
    public Updater? Updater { get; }
    public Memory Memory { get; private set; } = new();
    public Page? Current => _page;
    public Place Where => _place;
    /// <summary>For tests: what stands in the title bar and at the foot of the menu.</summary>
    internal IReadOnlyList<string> Said => [_switcher.Words, _server.Words];

    private Gate Now => !Core.IsConnected || Core.Family.State == FamilyState.SignedOut ? Gate.Connect : Core.Family.Circle is not null ? Gate.Open : Core.Family.Me is { Circles.Count: 0 } ? Gate.Welcome : Gate.Wait;

    public void Go(Place place) => Open(place, place switch
    {
        Place.Calendar => () => new CalendarPage(this),
        Place.Lists => () => new ListsPage(this),
        Place.Meals => () => new MealsPage(this),
        Place.Recipes => () => new RecipesPage(this),
        Place.Board => () => new BoardPage(this),
        Place.Family => () => new FamilyPage(this),
        Place.Settings => () => new SettingsPage(this),
        Place.About => () => new AboutPage(this),
        _ => () => new TodayPage(this)
    });

    /// <summary>Shows a page under an entry of the menu.</summary>
    /// <param name="needsCircle">False for what also works without one: the settings, the first circle.</param>
    public void Open(Place place, Func<Page> make, bool needsCircle = true)
    {
        (_place, _gate, _circle) = (place, Now, Core.Family.Circle?.Id);
        needsCircle &= place is not (Place.Settings or Place.About);
        _page?.Leave();
        _page = !needsCircle ? make() : _gate switch { Gate.Connect => new ConnectPage(this), Gate.Welcome => new WelcomePage(this), Gate.Wait => new WaitPage(this), _ => make() };
        _host.Content = _page;
        _nav.Select(place == Place.About ? null : _items[place]);
        _page.Refresh();
        _ = _page.LoadAsync();
    }

    public void ShowSettings(SettingsTab tab)
    {
        Go(Place.Settings);
        (_page as SettingsPage)?.Choose(tab);
    }

    private IEnumerable<Control> CircleMenu()
    {
        var family = Core.Family;
        foreach (var circle in family.Me?.Circles ?? [])
        {
            var item = Ui.MenuItem("check", circle.Name, () => Choose(circle.Id));
            // The tick stands only at the one that is shown.
            if (circle.Id != family.Circle?.Id) item.Icon = new Ellipse { Width = 10, Height = 10, Fill = Ui.Colour(circle.Color) };
            yield return item;
        }
        if (family.Me is { Circles.Count: > 0 }) yield return new Separator();
        yield return Ui.MenuItem("plus", T("Neuer Kreis …", "New circle …"), () => Open(Place.Family, () => new CirclePage(this, isNew: true), needsCircle: false));
        yield return Ui.MenuItem("mail", T("Einladung annehmen …", "Accept an invitation …"), () => Open(Place.Family, () => new JoinPage(this), needsCircle: false));
    }

    private async void Choose(long circle)
    {
        // What does not work without a connection stays as it is; the line at the foot says so.
        try { await Core.Family.ChooseAsync(circle); }
        catch (Exception exception) when (exception is HttpRequestException or MatFamilyDesktop.Core.Server.FamilyException or NotConnectedException) { }
    }

    private void OnChanged() => Ui.Post(Refresh);
    private void OnChangedElsewhere() => Ui.Post(() => _ = _page?.LoadAsync());

    internal void Refresh()
    {
        var family = Core.Family;
        _switcher.Show(family.Circle);
        _switcher.IsVisible = Core.IsConnected && family.State != FamilyState.SignedOut && family.Me is not null;
        _server.Show(Core);
        _nav.UpdateVersion = Updater?.Found?.Version;
        if (Now != _gate || family.Circle?.Id != _circle)
        {
            if (family.Circle?.Id != _circle) Memory = new Memory();
            // Settings stay open: from there somebody connects or disconnects.
            if (_place is Place.Settings or Place.About) (_gate, _circle) = (Now, family.Circle?.Id);
            else { Go(_place); return; }
        }
        _page?.Refresh();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled) return;
        if (e.Key == Key.F5 && e.KeyModifiers == KeyModifiers.None)
        {
            _ = _page?.LoadAsync();
            e.Handled = true;
            return;
        }
        if (e.KeyModifiers != (OperatingSystem.IsMacOS() ? KeyModifiers.Meta : KeyModifiers.Control)) return;
        Place? place = e.Key switch
        {
            Key.D1 => Place.Today, Key.D2 => Place.Calendar, Key.D3 => Place.Lists, Key.D4 => Place.Meals, Key.D5 => Place.Recipes, Key.D6 => Place.Board, Key.D7 => Place.Family, Key.OemComma => Place.Settings, _ => null
        };
        if (place is { } to) Go(to);
        else if (e.Key == Key.B) _nav.IsFolded = !_nav.IsFolded;
        else if (e.Key == Key.N) _page?.New();
        else if (e.Key == Key.R) _ = _page?.LoadAsync();
        else return;
        e.Handled = true;
    }

    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        _nav.ApplyWindowWidth(e.NewSize.Width);
    }
}

/// <summary>In the middle of the title bar: which circle is shown, and the way to the others.</summary>
internal sealed class CircleSwitcher : Button
{
    private readonly Ellipse _dot = new() { Width = 10, Height = 10, VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock _words = new() { VerticalAlignment = VerticalAlignment.Center, FontWeight = FontWeight.SemiBold, MaxWidth = 320, TextTrimming = TextTrimming.CharacterEllipsis };

    /// <param name="menu">The entries, made when it opens.</param>
    public CircleSwitcher(Func<IEnumerable<Control>> menu)
    {
        this.Themed("MatButton.Ghost");
        (HorizontalAlignment, VerticalAlignment) = (HorizontalAlignment.Center, VerticalAlignment.Center);
        _words.Use(TextBlock.ForegroundProperty, "Mat.Text");
        Content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 9, Children = { _dot, _words, new MatIcon { Icon = "chevron-down", Size = 14 } } };
        Flyout = new MatFreshMenu(menu) { Placement = PlacementMode.Bottom };
    }

    protected override Type StyleKeyOverride => typeof(Button);
    public string Words => _words.Text ?? "";

    public void Show(Circle? circle)
    {
        _dot.IsVisible = circle is not null;
        _dot.Fill = Ui.Colour(circle?.Color);
        _words.Text = circle?.Name ?? T("Kreis wählen", "Choose a circle");
        this.Named(F("{0}: Kreis wechseln", "{0}: change the circle", _words.Text));
        ToolTip.SetTip(this, T("Kreis wechseln", "Change the circle"));
    }
}

/// <summary>The connection at the foot of the menu.</summary>
internal sealed class ServerLine : Button
{
    private readonly Ellipse _dot = new() { Width = 8, Height = 8, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, -2, -1) };
    private readonly TextBlock _words = new() { FontSize = MatTokens.Type.FsSm, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = 170 };

    public ServerLine(Action open)
    {
        this.Themed("MatButton.Ghost");
        (HorizontalAlignment, HorizontalContentAlignment, Padding) = (HorizontalAlignment.Stretch, HorizontalAlignment.Left, new Thickness(8, 0));
        Content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 9, Children = { new Panel { Children = { new MatIcon { Icon = "server", Size = 18 }, _dot } }, _words } };
        Click += (_, _) => open();
    }

    protected override Type StyleKeyOverride => typeof(Button);
    public string Words => _words.Text ?? "";

    /// <summary>In the folded menu only the icon and its dot are left.</summary>
    public bool IsFolded
    {
        get => !_words.IsVisible;
        set
        {
            _words.IsVisible = !value;
            HorizontalContentAlignment = value ? HorizontalAlignment.Center : HorizontalAlignment.Left;
        }
    }

    public void Show(MatFamilyApp core)
    {
        var settings = core.Settings.Read();
        var (colour, state) = StateOf(core.Family.State);
        _words.Text = !core.IsConnected ? T("MatFamily verbinden", "Connect MatFamily") : Uri.TryCreate(settings.Server, UriKind.Absolute, out var address) ? address.Authority : settings.Server;
        _dot.IsVisible = core.IsConnected;
        _dot.Use(Shape.FillProperty, colour);
        ToolTip.SetTip(this, core.IsConnected ? $"{state}\n{settings.AccountName}" : state);
        this.Named($"{_words.Text}, {state}");
    }

    public static (string Colour, string Words) StateOf(FamilyState state) => state switch
    {
        FamilyState.Connected => ("Mat.Success", T("Verbunden", "Connected")),
        FamilyState.Connecting => ("Mat.TextFaint", T("Verbindet …", "Connecting …")),
        FamilyState.Away => ("Mat.Warning", T("Nicht erreichbar", "Not reachable")),
        FamilyState.Locked => ("Mat.Warning", T("Schlüsselbund gesperrt", "Keyring locked")),
        FamilyState.SignedOut => ("Mat.Danger", T("Abgemeldet", "Signed out")),
        _ => ("Mat.TextFaint", T("Nicht verbunden", "Not connected"))
    };
}
