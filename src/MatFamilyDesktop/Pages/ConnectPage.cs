using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using MatDesktop;
using MatFamilyDesktop.Core.Business;

namespace MatFamilyDesktop.Pages;

/// <summary>The address, then the browser. The code stands in both, so nobody confirms somebody else's computer.</summary>
internal sealed class ConnectPage : Page
{
    private readonly TextBox _address = new() { Watermark = "https://" };
    private readonly Button _connect;
    private readonly MatFormField _field;
    private readonly MatActionBar _start;
    private readonly Border _waiting;
    private readonly SelectableTextBlock _code = new() { FontFamily = MatTheme.MonoFont(), FontWeight = Avalonia.Media.FontWeight.SemiBold, LetterSpacing = 3 };
    private CancellationTokenSource? _attempt;
    private string _page = "";

    public ConnectPage(MainWindow window) : base(window, T("Mit MatFamily verbinden", "Connect to MatFamily"), T("Kalender, Listen und Fotos deiner Familie auf diesem Computer.", "The calendar, lists and photos of your family on this computer."))
    {
        _address.Text = window.Core.Settings.Read().Server;
        _address.KeyDown += (_, pressed) => { if (pressed.Key == Key.Enter) Connect(); };
        _field = Fields.Add("server", T("Adresse eures MatFamily", "Address of your MatFamily"), _address);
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
        Frame.Body = MatPage.FormBody(new StackPanel { Spacing = 14, Children = { _field, _waiting } }, 560);
        Frame.SetFooter(_start);
    }

    /// <summary>The tests press "Confirm" themselves.</summary>
    internal static Action<string> OpenBrowser { get; set; } = Ui.OpenPage;

    internal string Address { set => _address.Text = value; }

    public override void Refresh()
    {
        if (Family.State == FamilyState.SignedOut && !Frame.Message.HasMessage) Frame.Message.Show(T("Die Verbindung wurde getrennt. Melde dich noch einmal an.", "The connection has ended. Sign in once more."), MatInfoSeverity.Warning);
    }

    internal async void Connect()
    {
        if (_attempt is not null) return;
        using var attempt = _attempt = CancellationTokenSource.CreateLinkedTokenSource(Left);
        _connect.IsEnabled = _address.IsEnabled = false;
        var isConnected = await TryAsync(() => Window.Core.ConnectAsync(_address.Text ?? "", start => Ui.Post(() =>
        {
            if (_attempt != attempt) return;
            (_page, _code.Text) = (start.VerificationUrl, start.UserCode);
            (_waiting.IsVisible, _field.IsVisible, _start.IsVisible) = (true, false, false);
            OpenBrowser(start.VerificationUrl);
        }), attempt.Token));
        _attempt = null;
        // The window opens the family itself; who has gone to another page meanwhile stays there.
        if (isConnected && Window.Current == this) Window.Go(Place.Today);
        else (_waiting.IsVisible, _field.IsVisible, _start.IsVisible, _connect.IsEnabled, _address.IsEnabled) = (false, true, true, true, true);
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
