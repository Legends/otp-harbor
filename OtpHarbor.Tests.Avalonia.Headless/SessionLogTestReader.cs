using TOTP.Core.Services.Interfaces;

namespace TOTP.Tests.Avalonia.Headless;

internal sealed class SessionLogTestReader : ISessionLogReader
{
    public SessionLogSnapshot Snapshot { get; set; } = new("app20261223.log", "A session entry");

    public Task<SessionLogSnapshot> ReadLatestAsync() => Task.FromResult(Snapshot);
}
