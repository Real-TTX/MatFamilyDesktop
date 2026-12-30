using Avalonia.Controls;
using MatDesktop;
using MatFamilyDesktop.Core.Business;
using MatFamilyDesktop.Core.Models;
using MatFamilyDesktop.Core.Server;

namespace MatFamilyDesktop.Pages;

/// <summary>One page of the window in the frame every program of the family has: title, messages, content, buttons below.</summary>
internal abstract class Page : UserControl
{
    private readonly CancellationTokenSource _left = new();
    private bool _saysAway;

    protected Page(MainWindow window, string title, string? intro = null)
    {
        (Window, Frame) = (window, new MatPage(title, intro));
        Content = Frame;
    }

    protected MainWindow Window { get; }
    protected MatPage Frame { get; }
    protected Family Family => Window.Core.Family;
    /// <summary>The circle that is shown; a page of the family is never open without one.</summary>
    protected Circle Circle => Family.Circle ?? throw new NotConnectedException();
    /// <summary>The fields of a form: what the server says about one of them stands there.</summary>
    protected MatFormFields Fields { get; } = new();
    /// <summary>Ends with the page.</summary>
    protected CancellationToken Left => _left.Token;

    /// <summary>Shows the last answer at once and asks for the present one: when the page opens and when somebody has changed something.</summary>
    public virtual Task LoadAsync() => Task.CompletedTask;

    /// <summary>The connection, the person or the circle is another one.</summary>
    public virtual void Refresh()
    {
        if (Family.State is FamilyState.Away or FamilyState.Locked)
        {
            var words = Family.State == FamilyState.Locked ? new NotConnectedException(isKeyringLocked: true).Message : Family.LastAnswer is { } last ? F("Keine Verbindung zu MatFamily. Stand: {0}.", "No connection to MatFamily. As of: {0}.", Words.When(last)) : T("MatFamily ist gerade nicht erreichbar.", "MatFamily cannot be reached right now.");
            if (_saysAway || !Frame.Message.HasMessage) Frame.Message.Show(words, MatInfoSeverity.Warning);
            _saysAway = true;
        }
        else if (_saysAway)
        {
            Frame.Message.Hide();
            _saysAway = false;
        }
    }

    /// <summary>Ctrl+N: the first thing one adds here.</summary>
    public virtual void New() { }

    public virtual void Leave() => _left.Cancel();

    /// <summary>Asks and shows; without a connection the last answer stays.</summary>
    protected Task ShowAsync<T>(Question<T> question, Action<T> show) where T : class => TryAsync(() => Family.ShowAsync(question, show, Left), isAsking: true);

    /// <summary>Runs what a button does; what goes wrong is said on the page.</summary>
    /// <returns>True when it has worked and the page is still open.</returns>
    protected async Task<bool> TryAsync(Func<Task> work, bool isAsking = false)
    {
        if (!isAsking)
        {
            Frame.Message.Hide();
            _saysAway = false;
            Fields.Clear();
        }
        try
        {
            await work();
            return !Left.IsCancellationRequested;
        }
        catch (OperationCanceledException) { }
        catch (Exception) when (Left.IsCancellationRequested) { }
        catch (HttpRequestException)
        {
            if (!isAsking) Frame.Message.Show(T("MatFamily ist gerade nicht erreichbar.", "MatFamily cannot be reached right now."), MatInfoSeverity.Error);
        }
        // Refresh says it, and takes it back.
        catch (NotConnectedException exception) when (isAsking && exception.IsKeyringLocked) { }
        // The window sends the person to the sign-in.
        catch (FamilyException exception) when (exception.IsSignedOut) { }
        catch (FormException exception) { Fields.ShowError(exception.Field, exception.Message); }
        catch (FamilyException exception)
        {
            var words = exception.IsMissing && exception.Message.Length == 0 ? T("Das gibt es nicht mehr.", "This does not exist any more.") : exception.Message;
            if (!Fields.ShowError(exception.Field, words)) Frame.Message.Show(words, MatInfoSeverity.Error);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or NotConnectedException or InvalidOperationException)
        {
            Frame.Message.Show(exception.Message, MatInfoSeverity.Error);
        }
        return false;
    }

    /// <summary>What a button starts.</summary>
    protected void Run(Func<Task> work) => _ = TryAsync(work);

    /// <summary>Save: once, and then on to somewhere else.</summary>
    protected Button Save(Func<Task> work, Action then, string? text = null, string icon = "check")
    {
        Button button = null!;
        button = Ui.Button(icon, text ?? T("Speichern", "Save"), async () =>
        {
            button.IsEnabled = false;
            var isDone = await TryAsync(work);
            button.IsEnabled = true;
            if (isDone) then();
        }, isPrimary: true);
        button.IsDefault = true;
        return button;
    }

    protected static Button Back(Action to) => Ui.Button("back", T("Zurück", "Back"), to);

    /// <summary>Deletes after a question.</summary>
    protected Button Delete(string text, string question, Func<Task> work, Action then, string? confirm = null) => Ui.Danger("trash", text, async () =>
    {
        if (await Dialogs.ConfirmDialog.AskAsync(Window, text + "?", question, confirm ?? T("Löschen", "Delete"), isDestructive: true) && await TryAsync(work)) then();
    });
}

/// <summary>Something typed into a field cannot be used; it is said at the field.</summary>
internal sealed class FormException(string field, string message) : Exception(message)
{
    public string Field { get; } = field;
}
