using Avalonia.Media.Imaging;
using Avalonia.Threading;
using MatDesktop;
using MatFamilyDesktop.Core.Business;
using MatFamilyDesktop.Core.Server;

namespace MatFamilyDesktop;

/// <summary>The icon next to the clock or in the menu bar: how the connection is, the window, and what is to be said (events, tasks, the board).</summary>
internal sealed class TrayIcon : IDisposable
{
    private readonly App _app;
    private readonly MatFamilyApp _core;
    private readonly MatTrayMenu _menu;
    private readonly MatTray _tray;
    private readonly Reminders _reminders;
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(15) };
    private bool _isLooking;

    public TrayIcon(App app, MatFamilyApp core)
    {
        (_app, _core, _reminders) = (app, core, new Reminders(core));
        _menu = new MatTrayMenu(App.ProductName, App.Version, app.Quit)
        {
            Open = () => app.ShowWindow(),
            Info = () => app.ShowWindow(window => window.Go(Place.About)),
            Settings = () => app.ShowWindow(window => window.Go(Place.Settings)),
            LogFolder = () => Ui.OpenExternal(core.Paths.LogFolder)
        };
        Fill();
        _tray = new MatTray(app, _menu, new Bitmap(Ui.Open(OperatingSystem.IsMacOS() ? "tray-macos.png" : "logo-64.png")));
        core.Family.Changed += OnChanged;
        core.Family.ChangedElsewhere += _reminders.Forget;
        _timer.Tick += (_, _) => _ = LookAsync();
        _timer.Start();
    }

    private void OnChanged() => Ui.Post(() =>
    {
        Fill();
        _tray.Refresh();
    });

    private void Fill()
    {
        var (_, words) = ServerLine.StateOf(_core.Family.State);
        _menu.State = _core.Family.State switch
        {
            FamilyState.NotConnected => MatState.NotSetUp,
            FamilyState.SignedOut => MatState.Custom(words, "--mat-danger", MatStateMark.Cross),
            FamilyState.Away or FamilyState.Locked => MatState.Custom(words, "--mat-warning", MatStateMark.Ring),
            _ => MatState.Custom(words, "--mat-success", MatStateMark.None)
        };
        _menu.ClearOwn();
        if (_core.Family.Circle is null) return;
        _menu.AddOwn(T("Kalender", "Calendar"), () => _app.ShowWindow(window => window.Go(Place.Calendar)));
        _menu.AddOwn(T("Listen", "Lists"), () => _app.ShowWindow(window => window.Go(Place.Lists)));
    }

    private async Task LookAsync()
    {
        if (_isLooking) return;
        _isLooking = true;
        try
        {
            foreach (var note in await _reminders.LookAsync(default))
                MatNotification.Show(note.Title, note.Text, isWarning: false, () => _app.ShowWindow(window => window.Go(note.Place switch { NotePlace.Board => Place.Board, NotePlace.Lists => Place.Lists, _ => Place.Calendar })));
        }
        // Without a connection there is nothing new; it looks again.
        catch (Exception exception) when (exception is HttpRequestException or FamilyException or NotConnectedException or OperationCanceledException) { }
        finally { _isLooking = false; }
    }

    public void Dispose()
    {
        _timer.Stop();
        _core.Family.Changed -= OnChanged;
        _core.Family.ChangedElsewhere -= _reminders.Forget;
        _tray.Dispose();
    }
}
