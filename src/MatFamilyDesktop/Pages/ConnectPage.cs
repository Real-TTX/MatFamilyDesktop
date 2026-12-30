using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using MatDesktop;
using MatFamilyDesktop.Controls;
using MatFamilyDesktop.Core.Business;
using MatFamilyDesktop.Core.Models;
using MatFamilyDesktop.Core.Server;

namespace MatFamilyDesktop.Pages;

/// <summary>MatCloud or a MatFamily of one's own and its address, then the browser. The code stands in both, so nobody confirms somebody else's computer.</summary>
internal sealed class ConnectPage : Page
{
    private readonly TextBox _address = new() { Watermark = "https://" };
    private readonly Choice<FamilyHost> _host;
    private readonly Button _connect;
    private readonly StackPanel _fields;
    private readonly MatActionBar _start;
    private readonly Border _waiting;
    private readonly SelectableTextBlock _code = new() { FontFamily = MatTheme.MonoFont(), FontWeight = Avalonia.Media.FontWeight.SemiBold, LetterSpacing = 3 };
    private CancellationTokenSource? _attempt;
    private string _page = "";

    public ConnectPage(MainWindow window) : base(window, T("Mit MatFamily verbinden", "Connect to MatFamily"), T("Kalender, Listen und Fotos deiner Familie auf diesem Computer.", "The calendar, lists and photos of your family on this computer."))
    {
        var settings = window.Core.Settings.Read();
        // A computer that was never connected begins with MatCloud.
        _host = new Choice<FamilyHost>(T("Wo ist eure Familie?", "Where is your family?"), [(FamilyHost.Cloud, "MatCloud"), (FamilyHost.Own, T("Eigenes MatFamily", "Your own MatFamily"))], settings.Server.Length == 0 ? FamilyHost.Cloud : settings.Host);
        _address.Text = settings.Server.Length == 0 ? FamilyClient.CloudAddress : settings.Server;
        _host.SelectionChanged += (_, _) => _address.Text = _host.Chosen == settings.Host && settings.Server.Length > 0 ? settings.Server : _host.Chosen == FamilyHost.Cloud ? FamilyClient.CloudAddress : "";
        _address.KeyDown += (_, pressed) => { if (pressed.Key == Key.Enter) Connect(); };
        _fields = new StackPanel { Spacing = 14, Children = { Fields.Add("host", T("Wo ist eure Familie?", "Where is your family?"), _host), Fields.Add("server", T("Adresse", "Address"), _address) } };
        _code.Use(TextBlock.FontSizeProperty, "Mat.FontSize3xl").Use(TextBlock.ForegroundProperty, "Mat.AccentText");
        _waiting = Ui.Card(new StackPanel
        {
            Spacing = 10,
            Children =
            {
                Ui.Text(T("Dein Code", "Your code"), "MatText.Muted"), _code, Ui.Text(T("Bestätige diesen Computer im Browser. Dort steht derselbe Code.", "Confirm this computer in the browser. It shows the same code.")),
                new MatActionBar { Children = { Ui.Button("external", T("Browser noch einmal öffnen", "Open the browser again"), () => Ui.OpenPage(_page)), Ui.Button("x", T("Abbrechen", "Cancel"), () => _attempt?.Cancel()) } }
            }
        });
        _waiting.IsVisible = false;
        _connect = Ui.Button("globe", T("Im Browser anmelden", "Sign in with the browser"), Connect, isPrimary: true);
        _start = new MatActionBar { Children = { _connect } };
        Frame.Body = MatPage.FormBody(new StackPanel { Spacing = 14, Children = { _fields, _waiting } }, 560);
        Frame.SetFooter(_start);
    }

    /// <summary>The tests press "Confirm" themselves.</summary>
    internal static Action<string> OpenBrowser { get; set; } = Ui.OpenPage;

    internal FamilyHost Host { set => _host.Choose(value); }
    internal string Address { get => _address.Text ?? ""; set => _address.Text = value; }

    public override void Refresh()
    {
        if (Family.State == FamilyState.SignedOut && !Frame.Message.HasMessage) Frame.Message.Show(T("Die Verbindung wurde getrennt. Melde dich noch einmal an.", "The connection has ended. Sign in once more."), MatInfoSeverity.Warning);
    }

    internal async void Connect()
    {
        if (_attempt is not null) return;
        using var attempt = _attempt = CancellationTokenSource.CreateLinkedTokenSource(Left);
        _connect.IsEnabled = _fields.IsEnabled = false;
        var isConnected = await TryAsync(() => Window.Core.ConnectAsync(Address, _host.Chosen, start => Ui.Post(() =>
        {
            if (_attempt != attempt) return;
            (_page, _code.Text) = (start.VerificationUrl, start.UserCode);
            (_waiting.IsVisible, _fields.IsVisible, _start.IsVisible) = (true, false, false);
            OpenBrowser(start.VerificationUrl);
        }), attempt.Token));
        _attempt = null;
        // The window opens the family itself; who has gone to another page meanwhile stays there.
        if (isConnected && Window.Current == this) Window.Go(Place.Today);
        else (_waiting.IsVisible, _fields.IsVisible, _start.IsVisible, _connect.IsEnabled, _fields.IsEnabled) = (false, true, true, true, true);
    }

    public override void Leave()
    {
        base.Leave();
        _attempt?.Cancel();
    }
}

/// <summary>Signed in, but the family has not answered yet.</summary>
internal sealed class WaitPage : Page
{
    public WaitPage(MainWindow window) : base(window, "") => Show();

    public override void Refresh() => Show();

    private void Show() => Frame.Body = Family.State == FamilyState.Away
        ? new MatEmptyState("server", T("MatFamily ist nicht erreichbar", "MatFamily cannot be reached"), T("Prüfe, ob dieser Computer im Netz ist.", "Check whether this computer is online."), Ui.Button("refresh", T("Noch einmal versuchen", "Try again"), () => Run(() => Family.RefreshAsync(Left)), isPrimary: true))
        : Family.State == FamilyState.Locked ? new MatEmptyState("key", T("Der Schlüsselbund ist gesperrt", "The keyring is locked"), T("Starte MatFamily neu und gib sein Kennwort ein.", "Restart MatFamily and enter its password."), null)
        : new ProgressBar { IsIndeterminate = true, Width = 180, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }.Named(T("Wird geladen", "Loading"));
}

/// <summary>Signed in, but in no circle yet.</summary>
internal sealed class WelcomePage : Page
{
    public WelcomePage(MainWindow window) : base(window, F("Willkommen, {0}", "Welcome, {0}", window.Core.Family.Me?.Person.Name ?? ""))
    {
        var make = Ui.Button("plus", T("Kreis anlegen", "Make a circle"), () => window.Open(Place.Family, () => new CirclePage(window, isNew: true), needsCircle: false), isPrimary: true);
        var join = Ui.Button("mail", T("Einladung annehmen", "Accept an invitation"), () => window.Open(Place.Family, () => new JoinPage(window), needsCircle: false));
        Frame.Body = new MatEmptyState("home", T("Womit fangt ihr an?", "Where do you start?"), T("Lege einen Kreis für eure Familie an oder nimm eine Einladung an.", "Make a circle for your family or accept an invitation."), make);
        Frame.SetFooter(new MatActionBar { Children = { join } });
    }
}
