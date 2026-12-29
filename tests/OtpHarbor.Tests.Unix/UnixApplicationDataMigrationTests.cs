using TOTP.Platform.Linux;
using TOTP.Platform.MacOS;
using TOTP.Platform.Unix;

namespace TOTP.Tests.Unix;

public sealed class UnixApplicationDataMigrationTests : IDisposable
{
    private readonly DirectoryInfo _home = Directory.CreateTempSubdirectory("otp-harbor-paths-");

    [Fact]
    public void MacOS_MigratesSupportAndLogsTogether()
    {
        var paths = new MacOSApplicationPaths(_home.FullName, _home.FullName);
        var support = Path.Combine(_home.FullName, "Library", "Application Support", "TOTP-Manager");
        var logs = Path.Combine(_home.FullName, "Library", "Logs", "TOTP-Manager");
        Directory.CreateDirectory(support);
        Directory.CreateDirectory(logs);
        File.WriteAllText(Path.Combine(support, "master.vault"), "synthetic");
        File.WriteAllText(Path.Combine(logs, "app.log"), "log");

        paths.MigrateLegacyDirectories();

        Assert.Equal("synthetic", File.ReadAllText(paths.VaultFilePath));
        Assert.Equal("log", File.ReadAllText(paths.LogFilePath));
        Assert.False(Directory.Exists(support));
        Assert.False(Directory.Exists(logs));
    }

    [Fact]
    public void AndroidFiles_MigratesPrivateDataWithoutMovingCache()
    {
        var files = Root("files");
        var legacy = Directory.CreateDirectory(Path.Combine(files, "TOTP-Manager"));
        File.WriteAllText(Path.Combine(legacy.FullName, "authorization-envelope.bin"), "synthetic");
        var cache = Directory.CreateDirectory(Root("cache"));

        UnixApplicationDataMigration.Migrate("TOTP-Manager", files);

        Assert.Equal("synthetic", File.ReadAllText(Path.Combine(files, "otp-harbor", "authorization-envelope.bin")));
        Assert.False(Directory.Exists(legacy.FullName));
        Assert.True(Directory.Exists(cache.FullName));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Migration_PreservesCompleteDirectoriesAndIsRepeatable(bool sharedRoot)
    {
        var data = Root("data");
        var config = sharedRoot ? data + Path.DirectorySeparatorChar : Root("config");
        var state = sharedRoot ? data : Root("state");
        var paths = new LinuxApplicationPaths(_home.FullName, _home.FullName, config, data, state);
        Directory.CreateDirectory(paths.ApplicationDataDirectory);
        WriteLegacy(data, "master.vault");
        WriteLegacy(data, "master.vault.bak5");
        WriteLegacy(data, "authorization-envelope.bin");
        WriteLegacy(data, "authorization-envelope.bin.previous");
        WriteLegacy(data, "BrandIcons/pack");
        WriteLegacy(config, "preferences.json");
        WriteLegacy(state, "logs/app.log");
        WriteLegacy(state, "autoupdate-state.json");

        paths.MigrateLegacyDirectories();
        paths.MigrateLegacyDirectories();

        Assert.Equal("master.vault", File.ReadAllText(paths.VaultFilePath));
        Assert.Equal("master.vault.bak5", File.ReadAllText(paths.VaultFilePath + ".bak5"));
        Assert.Equal("authorization-envelope.bin", File.ReadAllText(paths.AuthorizationEnvelopeFilePath));
        Assert.Equal("authorization-envelope.bin.previous", File.ReadAllText(paths.AuthorizationEnvelopeFilePath + ".previous"));
        Assert.Equal("BrandIcons/pack", File.ReadAllText(Path.Combine(paths.ApplicationDataDirectory, "BrandIcons", "pack")));
        Assert.Equal("preferences.json", File.ReadAllText(paths.PreferencesFilePath));
        Assert.Equal("logs/app.log", File.ReadAllText(paths.LogFilePath));
        Assert.Equal("autoupdate-state.json", File.ReadAllText(paths.UpdateStateFilePath));
        Assert.False(Directory.Exists(Legacy(data)));
        Assert.False(Directory.Exists(Legacy(config)));
        Assert.False(Directory.Exists(Legacy(state)));
    }

    [Fact]
    public void Migration_ResumesAfterDataAlreadyMoved()
    {
        var paths = CreatePaths();
        Directory.CreateDirectory(paths.ApplicationDataDirectory);
        File.WriteAllText(paths.VaultFilePath, "existing");
        WriteLegacy(Root("config"), "preferences.json");

        paths.MigrateLegacyDirectories();

        Assert.Equal("existing", File.ReadAllText(paths.VaultFilePath));
        Assert.Equal("preferences.json", File.ReadAllText(paths.PreferencesFilePath));
    }

    [Fact]
    public void Migration_RejectsConflictingDirectoriesBeforeMovingData()
    {
        var paths = CreatePaths();
        WriteLegacy(Root("data"), "master.vault");
        WriteLegacy(Root("config"), "preferences.json");
        Directory.CreateDirectory(Path.GetDirectoryName(paths.PreferencesFilePath)!);
        File.WriteAllText(paths.PreferencesFilePath, "existing");

        Assert.Throws<IOException>(paths.MigrateLegacyDirectories);

        Assert.False(Directory.Exists(paths.ApplicationDataDirectory));
        Assert.Equal("master.vault", File.ReadAllText(Path.Combine(Legacy(Root("data")), "master.vault")));
        Assert.Equal("existing", File.ReadAllText(paths.PreferencesFilePath));
        Assert.Equal("preferences.json", File.ReadAllText(Path.Combine(Legacy(Root("config")), "preferences.json")));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Migration_RejectsLinkedStorageDirectories(bool legacy)
    {
        if (OperatingSystem.IsWindows()) return;
        var paths = CreatePaths();
        var target = Directory.CreateDirectory(Root("target"));
        Directory.CreateDirectory(Root("data"));
        var link = legacy ? Legacy(Root("data")) : paths.ApplicationDataDirectory;
        Directory.CreateSymbolicLink(link, target.FullName);

        Assert.Throws<IOException>(paths.MigrateLegacyDirectories);
        Assert.Equal(target.FullName, new DirectoryInfo(link).LinkTarget);
    }

    private LinuxApplicationPaths CreatePaths() =>
        new(_home.FullName, _home.FullName, Root("config"), Root("data"), Root("state"));

    private string Root(string name) => Path.Combine(_home.FullName, name);

    private static string Legacy(string root) => Path.Combine(root, "totp-manager");

    private static void WriteLegacy(string root, string file)
    {
        var path = Path.Combine(Legacy(root), file);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, file);
    }

    public void Dispose() => _home.Delete(recursive: true);
}
