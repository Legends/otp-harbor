using System.Text;
using System.Text.Json;
using FluentResults;
using Microsoft.Extensions.Logging;
using TOTP.Core.Enums;
using TOTP.Core.Security.Interfaces;
using TOTP.Core.Services.Interfaces;

namespace TOTP.Infrastructure.Services;

public sealed class AppearanceSettingsService : IAppearanceSettingsService
{
    private const int FormatVersion = 1;
    public const string FileName = "appearance-settings.json";

    private readonly string _settingsPath;
    private readonly IPlatformFileSecurity _fileSecurity;
    private readonly ILogger<AppearanceSettingsService> _logger;
    private readonly SemaphoreSlim _saveLock = new(1, 1);
    private Preferences _preferences = new(AppThemePreference.System, true);

    public AppearanceSettingsService(
        IPlatformApplicationPaths applicationPaths,
        IPlatformFileSecurity fileSecurity,
        ILogger<AppearanceSettingsService> logger)
    {
        ArgumentNullException.ThrowIfNull(applicationPaths);
        _fileSecurity = fileSecurity ?? throw new ArgumentNullException(nameof(fileSecurity));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _settingsPath = Path.Combine(
            applicationPaths.ApplicationDataDirectory,
            FileName);
        TryLoad();
    }

    public event EventHandler? PreferenceChanged;

    public AppThemePreference ThemePreference => Volatile.Read(ref _preferences).Theme;

    public bool UseCompactAccountLayout => Volatile.Read(ref _preferences).UseCompactAccountLayout;

    public Task<Result> SetThemePreferenceAsync(
        AppThemePreference preference,
        CancellationToken cancellationToken = default) =>
        SaveAsync(preference, null, cancellationToken);

    public Task<Result> SetAppearancePreferencesAsync(
        AppThemePreference theme,
        bool useCompactAccountLayout,
        CancellationToken cancellationToken = default) =>
        SaveAsync(theme, useCompactAccountLayout, cancellationToken);

    private async Task<Result> SaveAsync(
        AppThemePreference preference, bool? useCompactAccountLayout, CancellationToken cancellationToken)
    {
        if (!Enum.IsDefined(preference))
            return Result.Fail("The requested appearance theme is invalid.");

        await _saveLock.WaitAsync(cancellationToken);
        string? temporaryPath = null;
        try
        {
            var current = Volatile.Read(ref _preferences);
            var next = new Preferences(preference, useCompactAccountLayout ?? current.UseCompactAccountLayout);
            if (current == next) return Result.Ok();
            var directory = Path.GetDirectoryName(_settingsPath)
                ?? throw new InvalidOperationException("The appearance settings directory is unavailable.");
            Directory.CreateDirectory(directory);
            _fileSecurity.RestrictDirectoryToCurrentUser(directory);
            temporaryPath = $"{_settingsPath}.{Guid.NewGuid():N}.tmp";
            var layout = next.UseCompactAccountLayout ? "true" : "false";
            var json = $"{{\"version\":{FormatVersion},\"theme\":\"{next.Theme}\",\"compactAccounts\":{layout}}}";
            await File.WriteAllBytesAsync(
                temporaryPath,
                Encoding.UTF8.GetBytes(json),
                cancellationToken);
            _fileSecurity.RestrictFileToCurrentUser(temporaryPath);
            File.Move(temporaryPath, _settingsPath, overwrite: true);
            temporaryPath = null;
            _fileSecurity.RestrictFileToCurrentUser(_settingsPath);
            Volatile.Write(ref _preferences, next);
            PreferenceChanged?.Invoke(this, EventArgs.Empty);
            return Result.Ok();
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex) when (ex is IOException
                                   or UnauthorizedAccessException
                                   or InvalidOperationException)
        {
            _logger.LogWarning(ex, "Appearance settings could not be saved.");
            return Result.Fail("Appearance settings could not be saved.");
        }
        finally
        {
            if (temporaryPath is not null)
            {
                try
                {
                    File.Delete(temporaryPath);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    _logger.LogDebug("A temporary appearance settings file could not be removed.");
                }
            }
            _saveLock.Release();
        }
    }

    private void TryLoad()
    {
        try
        {
            if (!File.Exists(_settingsPath)) return;
            using var stream = new FileStream(
                _settingsPath,
                FileMode.Open,
                FileAccess.Read,
                FileShare.Read);
            if (stream.Length is <= 0 or > 4096) return;
            using var document = JsonDocument.Parse(stream, new JsonDocumentOptions
            {
                MaxDepth = 4,
                CommentHandling = JsonCommentHandling.Disallow,
                AllowTrailingCommas = false
            });
            var root = document.RootElement;
            if (!root.TryGetProperty("version", out var version)
                || version.ValueKind != JsonValueKind.Number
                || !version.TryGetInt32(out var parsedVersion)
                || parsedVersion != FormatVersion
                || !root.TryGetProperty("theme", out var theme)
                || theme.ValueKind != JsonValueKind.String
                || !Enum.TryParse<AppThemePreference>(theme.GetString(), out var parsed)
                || !Enum.IsDefined(parsed))
            {
                return;
            }

            var useCompactLayout = !root.TryGetProperty("compactAccounts", out var compact)
                || compact.ValueKind != JsonValueKind.False;
            Volatile.Write(ref _preferences, new Preferences(parsed, useCompactLayout));
        }
        catch (Exception ex) when (ex is IOException
                                   or UnauthorizedAccessException
                                   or JsonException
                                   or InvalidOperationException)
        {
            _logger.LogWarning(ex, "Appearance settings could not be loaded; the system theme will be used.");
        }
    }

    private sealed record Preferences(AppThemePreference Theme, bool UseCompactAccountLayout);
}
