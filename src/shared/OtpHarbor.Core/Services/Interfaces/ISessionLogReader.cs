namespace TOTP.Core.Services.Interfaces;

public interface ISessionLogReader
{
    Task<SessionLogSnapshot> ReadLatestAsync();
}

public sealed record SessionLogSnapshot(
    string? FileName = null,
    string Text = "",
    bool IsTruncated = false,
    bool ReadFailed = false);
