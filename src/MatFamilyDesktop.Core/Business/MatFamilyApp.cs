using MatFamilyDesktop.Core.Infrastructure;
using MatFamilyDesktop.Core.Models;
using MatFamilyDesktop.Core.Server;

namespace MatFamilyDesktop.Core.Business;

/// <summary>Everything one running MatFamily shares: its files, its connection and its log.</summary>
public sealed class MatFamilyApp : IDisposable
{
    private readonly ILoggerFactory _logs;
    private readonly TokenStore _tokens;
    private readonly HttpClient _http;
    private string? _token;
    /// <summary>Linux: the token lies in a closed keyring, and <see cref="Business.Family"/> waits until that is open.</summary>
    private volatile bool _isLocked;

    public MatFamilyApp(AppPaths paths, string version, HttpMessageHandler? handler = null, TimeProvider? time = null)
    {
        (Paths, Version, Time) = (paths, version, time ?? TimeProvider.System);
        _logs = LoggerFactory.Create(logging => logging.AddProvider(new FileLog(paths.LogFolder)));
        _tokens = new TokenStore(paths);
        // The window does not wait until somebody has typed the password of the keyring.
        _isLocked = _tokens.IsLocked;
        if (!_isLocked) _token = _tokens.Read();
        // Whoever asks sets the limits: the line for the changes stays open.
        _http = new HttpClient(handler ?? new SocketsHttpHandler { PooledConnectionLifetime = TimeSpan.FromMinutes(5), ConnectTimeout = TimeSpan.FromSeconds(15), UseCookies = false }) { Timeout = Timeout.InfiniteTimeSpan };
        Settings = new JsonFile<AppSettings>(paths.SettingsFile);
        Kept = new KeptAnswers(Path.Combine(paths.DataFolder, "kept"));
        Family = new Family(this);
    }

    /// <summary>What people call this computer; MATFAMILY_COMPUTER_NAME gives it another one, for example for pictures.</summary>
    public static string ComputerName { get; } = Environment.GetEnvironmentVariable("MATFAMILY_COMPUTER_NAME") is { Length: > 0 } name ? name : Environment.MachineName.Split('.')[0];

    public AppPaths Paths { get; }
    public string Version { get; }
    public TimeProvider Time { get; }
    public JsonFile<AppSettings> Settings { get; }
    public KeptAnswers Kept { get; }
    public Family Family { get; }

    public bool IsConnected => Settings.Read().Server.Length > 0 && (_token is not null || _isLocked);

    public ILogger<T> LogFor<T>() => _logs.CreateLogger<T>();

    internal FamilyClient Client() => Settings.Read() is { Server.Length: > 0 } settings && _token is { } token
        ? new FamilyClient(_http, settings.Server, settings.Host, token) : throw new NotConnectedException(_isLocked);

    /// <summary>Linux: goes on when the keyring with the token is open. The desktop asks for its password, once; after a "no" somebody may open it for another program.</summary>
    internal async Task OpenKeyringAsync(Action onLocked, CancellationToken cancellationToken)
    {
        if (!OperatingSystem.IsLinux() || !_isLocked) return;
        await LinuxApp.WaitForKeyringAsync(cancellationToken, onLocked);
        cancellationToken.ThrowIfCancellationRequested();
        _token = _tokens.Read();
        _isLocked = _token is null && _tokens.IsLocked;
    }

    /// <summary>Connects this computer: <paramref name="show"/> gets the address to open and the code to compare, then the person decides in the browser.</summary>
    public async Task ConnectAsync(string server, FamilyHost host, Action<DeviceStart> show, CancellationToken cancellationToken)
    {
        server = FamilyClient.Normalize(server);
        var client = new FamilyClient(_http, server, host, null);
        var start = await client.StartAsync(ComputerName, Version, cancellationToken);
        show(start);
        DeviceKey? key;
        while ((key = await client.PollAsync(start.DeviceCode, cancellationToken)) is null) await Task.Delay(TimeSpan.FromSeconds(Math.Max(1, start.Interval)), Time, cancellationToken);
        var me = await new FamilyClient(_http, server, host, key.Token).SendAsync<Me>(HttpMethod.Get, "me", null, cancellationToken);
        await Family.StopAsync();
        // Another person or another server: nothing of the one before may show up.
        var before = Settings.Read();
        if (before.Server != server || before.Account != me.Person.Email)
        {
            Kept.Clear();
            Settings.Update(settings => settings with { Circle = 0 });
        }
        await Task.Run(() => _tokens.Save(key.Token), CancellationToken.None);
        (_token, _isLocked) = (key.Token, false);
        Settings.Update(settings => settings with { Server = server, Host = host, Account = me.Person.Email, AccountName = me.Person.Name });
        Family.Start();
    }

    /// <summary>The data stay at the server. Without a connection the key is forgotten here all the same.</summary>
    public async Task DisconnectAsync(CancellationToken cancellationToken)
    {
        await Family.StopAsync();
        try { await Client().SignOutAsync(cancellationToken); }
        catch (Exception exception) when (exception is HttpRequestException or FamilyException or NotConnectedException) { LogFor<MatFamilyApp>().LogWarning("MatFamily was not told about the disconnecting: {Reason}", exception.Message); }
        await Task.Run(_tokens.Delete, CancellationToken.None);
        (_token, _isLocked) = (null, false);
        Kept.Clear();
        Settings.Update(settings => settings with { Server = "", Host = FamilyHost.Own, Account = "", AccountName = "", Circle = 0 });
        Family.Start();
    }

    public void Dispose()
    {
        Family.Dispose();
        _http.Dispose();
        _logs.Dispose();
    }
}

/// <param name="isKeyringLocked">Linux: it is, but its token lies in a closed keyring.</param>
public sealed class NotConnectedException(bool isKeyringLocked = false) : Exception(isKeyringLocked
    ? T("Der Schlüsselbund ist gesperrt. Starte MatFamily neu und gib sein Kennwort ein.", "The keyring is locked. Restart MatFamily and enter its password.")
    : T("Dieser Computer ist mit keinem MatFamily verbunden.", "This computer is not connected to a MatFamily."))
{
    public bool IsKeyringLocked => isKeyringLocked;
}
