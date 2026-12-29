using MatFamilyDesktop.Core.Business;
using MatFamilyDesktop.Core.Infrastructure;
using MatFamilyDesktop.Core.Models;

namespace MatFamilyDesktop.Tests;

/// <summary>A MatFamily of its own on this computer, with a clock that stands at the day of <see cref="FakeFamily"/>.</summary>
internal sealed class TestPlace : IDisposable
{
    private readonly string _root = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "matfamily-client-" + Guid.NewGuid().ToString("N"))).FullName;

    public FakeFamily Server { get; } = new();
    public Clock Time { get; } = new();

    public MatFamilyApp Start() => new(new AppPaths(_root) { IsSeparate = true }, "0.1.0", new Borrowed(Server), Time);

    public async Task<MatFamilyApp> ConnectAsync()
    {
        var app = Start();
        Server.Confirm();
        await app.ConnectAsync("family.example.com", FamilyHost.Own, _ => { }, default);
        await Until(() => app.Family.State == FamilyState.Connected && app.Family.Circle is not null);
        return app;
    }

    public static async Task Until(Func<bool> isSo)
    {
        for (var round = 0; round < 400 && !isSo(); round++) await Task.Delay(25);
        Assert.True(isSo());
    }

    public void Dispose()
    {
        for (var round = 0; ; round++)
        {
            try { Directory.Delete(_root, recursive: true); return; }
            catch (IOException) when (round < 20) { Thread.Sleep(50); }
        }
    }

    /// <summary>The app disposes of its handler; the server is still wanted for the next start.</summary>
    private sealed class Borrowed(HttpMessageHandler server) : DelegatingHandler(server)
    {
        protected override void Dispose(bool disposing) { }
    }

    /// <summary>Stands still until it is moved; what waits goes on in real time.</summary>
    internal sealed class Clock : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = new(FakeFamily.Today.ToDateTime(new TimeOnly(9, 12)), TimeZoneInfo.Local.GetUtcOffset(FakeFamily.Today.ToDateTime(new TimeOnly(9, 12))));
        public override DateTimeOffset GetUtcNow() => Now.ToUniversalTime();
    }
}
