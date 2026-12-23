using Serilog;
using TOTP.Infrastructure.Logging;

namespace TOTP.Tests.Services;

public sealed class SessionLogFileTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("otp-session-log-").FullName;

    [Fact]
    public async Task ReadLatest_ExcludesEarlierLaunchesAndFollowsTheFileSinkWhenItRolls()
    {
        var path = Path.Combine(_root, "app.log");
        using (var earlier = new LoggerConfiguration().WriteTo.File(path, rollingInterval: RollingInterval.Day)
                   .CreateLogger())
        {
            earlier.Information("Earlier launch only");
        }

        using var session = new SessionLogFile();
        using var logger = new LoggerConfiguration().WriteTo.File(
            new RedactingTextFormatter("{Message:lj}{NewLine}"), path,
            rollingInterval: RollingInterval.Day, fileSizeLimitBytes: 512, rollOnFileSizeLimit: true,
            hooks: session).CreateLogger();

        var priorFile = Assert.Single(Directory.GetFiles(_root, "*.log"));
        Assert.Equal(string.Empty, (await session.ReadLatestAsync()).Text);
        logger.Information("Current launch password=SyntheticFixture");
        var first = await session.ReadLatestAsync();
        Assert.Equal(Path.GetFileName(priorFile), first.FileName);
        Assert.Equal("Current launch password=[REDACTED]", first.Text);
        Assert.True(File.Exists(priorFile));

        logger.Information("{Padding}", new string('x', 512));
        logger.Information("Current launch after roll");
        var rolled = await session.ReadLatestAsync();
        Assert.NotEqual(first.FileName, rolled.FileName);
        Assert.Equal("Current launch after roll", rolled.Text);
        Assert.False(rolled.ReadFailed);
    }

    [Fact]
    public async Task ReadLatest_LimitsThePreviewToCompleteLinesAndDoesNotShowOldFiles()
    {
        using var session = new SessionLogFile();
        var path = Path.Combine(_root, "app.log");
        await File.WriteAllTextAsync(path, "Earlier launch\n", TestContext.Current.CancellationToken);
        Assert.Null((await session.ReadLatestAsync()).FileName);

        using var writer = new FileStream(path, FileMode.Append, FileAccess.Write, FileShare.Read);
        using var output = new StreamWriter(session.OnFileOpened(path, writer, System.Text.Encoding.UTF8));
        await output.WriteLineAsync(new string('x', SessionLogFile.PreviewByteLimit));
        await output.WriteLineAsync("Latest complete entry é");
        await output.WriteAsync("Still being written");
        await output.FlushAsync(TestContext.Current.CancellationToken);

        var snapshot = await session.ReadLatestAsync();
        Assert.True(snapshot.IsTruncated);
        Assert.Equal("Latest complete entry é", snapshot.Text);
    }

    [Fact]
    public async Task ReadLatest_ReportsAnUnavailableFileWithoutInterruptingTheWriter()
    {
        using var session = new SessionLogFile();
        using var writer = new MemoryStream();
        var path = Path.Combine(_root, "missing.log");
        Assert.Same(writer, session.OnFileOpened(path, writer, System.Text.Encoding.UTF8));
        writer.WriteByte(1);

        var snapshot = await session.ReadLatestAsync();
        Assert.True(snapshot.ReadFailed);
        Assert.Equal("missing.log", snapshot.FileName);
        Assert.Empty(snapshot.Text);
    }

    public void Dispose() => Directory.Delete(_root, recursive: true);
}
