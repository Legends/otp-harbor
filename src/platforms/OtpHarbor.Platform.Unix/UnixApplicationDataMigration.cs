using TOTP.Core.Common;

namespace TOTP.Platform.Unix;

public static class UnixApplicationDataMigration
{
    public static void Migrate(string legacyName, params string[] roots)
    {
        if (string.IsNullOrWhiteSpace(legacyName) || legacyName is "." or ".." || Path.GetFileName(legacyName) != legacyName)
            throw new ArgumentException("Expected a single legacy directory name.", nameof(legacyName));

        // Check every root first. A restart can resume after a partial move.
        var pending = new List<(string Source, string Destination, bool ReplaceEmpty)>();
        foreach (var root in roots.Select(Path.TrimEndingDirectorySeparator).Distinct(StringComparer.Ordinal))
        {
            if (!Path.IsPathFullyQualified(root))
                throw new ArgumentException("Application storage roots must be absolute.", nameof(roots));

            var source = Path.Combine(root, legacyName);
            var destination = Path.Combine(root, StringsConstants.AppDataDirectoryName);
            var hasSource = IsRegularDirectory(source);
            var hasDestination = IsRegularDirectory(destination);
            if (!hasSource) continue;

            if (hasDestination && Directory.EnumerateFileSystemEntries(destination).Any())
            {
                if (!Directory.EnumerateFileSystemEntries(source).Any()) continue;
                throw new IOException("Both the legacy and current application directories contain files.");
            }

            pending.Add((source, destination, hasDestination));
        }

        foreach (var (source, destination, replaceEmpty) in pending)
        {
            if (replaceEmpty) Directory.Delete(destination, recursive: false);
            Directory.Move(source, destination);
        }
    }

    private static bool IsRegularDirectory(string path)
    {
        FileAttributes attributes;
        try
        {
            attributes = File.GetAttributes(path);
        }
        catch (FileNotFoundException)
        {
            return false;
        }
        catch (DirectoryNotFoundException)
        {
            return false;
        }

        if ((attributes & FileAttributes.Directory) == 0 || (attributes & FileAttributes.ReparsePoint) != 0)
            throw new IOException("Application storage must be a directory without symbolic links.");

        return true;
    }
}
