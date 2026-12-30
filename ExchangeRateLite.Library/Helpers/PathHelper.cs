namespace ExchangeRateLite.Library.Helpers;

public static class PathHelper
{
    private static string? _localFolder;

    public static string LocalFolder
    {
        get
        {
            if (!string.IsNullOrWhiteSpace(_localFolder))
            {
                return _localFolder;
            }

            var overridePath = Environment.GetEnvironmentVariable(
                "EXCHANGE_RATE_LITE_DATA_DIR");
            if (!string.IsNullOrWhiteSpace(overridePath))
            {
                var overriddenFolder = EnsureWritable(
                    Path.GetFullPath(overridePath));
                _localFolder = overriddenFolder;
                return _localFolder;
            }

            var failures = new List<string>();
            foreach (var candidate in GetCandidateFolders())
            {
                try
                {
                    _localFolder = EnsureWritable(candidate);
                    return _localFolder;
                }
                catch (IOException ex)
                {
                    failures.Add($"{candidate}: {ex.Message}");
                }
            }

            throw new IOException(
                "无法找到可写的应用数据目录。请修复目录权限，或通过环境变量 EXCHANGE_RATE_LITE_DATA_DIR 指定其他目录。" +
                Environment.NewLine +
                string.Join(Environment.NewLine, failures));
        }
    }

    public static string GetLocalFilePath(string fileName) =>
        Path.Combine(LocalFolder, fileName);

    public static IReadOnlyList<string> GetLegacyLocalFilePaths(
        string fileName)
    {
        var overridePath = Environment.GetEnvironmentVariable(
            "EXCHANGE_RATE_LITE_DATA_DIR");
        return GetCandidateFolders()
        .Append(string.IsNullOrWhiteSpace(overridePath)
            ? string.Empty
            : Path.GetFullPath(overridePath))
        .Where(p => !string.IsNullOrWhiteSpace(p))
        .Select(folder => Path.Combine(folder, fileName))
        .Where(p => !string.IsNullOrWhiteSpace(p))
        .Select(Path.GetFullPath)
        .Distinct(
            OperatingSystem.IsWindows()
                ? StringComparer.OrdinalIgnoreCase
                : StringComparer.Ordinal)
        .ToList();
    }

    private static IReadOnlyList<string> GetCandidateFolders()
    {
        var candidates = new List<string>();
        var localApplicationData = Environment.GetFolderPath(
            Environment.SpecialFolder.LocalApplicationData);
        if (!string.IsNullOrWhiteSpace(localApplicationData))
        {
            candidates.Add(
                Path.Combine(
                    localApplicationData,
                    AppConstants.AppName));
        }

        var projectRoot = FindProjectRoot();
        if (projectRoot is not null)
        {
            candidates.Add(Path.Combine(
                projectRoot,
                ".runtime-data",
                AppConstants.AppName));
        }

        candidates.Add(Path.Combine(
            AppContext.BaseDirectory,
            "data"));
        candidates.Add(Path.Combine(
            Path.GetTempPath(),
            AppConstants.AppName));
        return candidates
            .Select(Path.GetFullPath)
            .Distinct(
                OperatingSystem.IsWindows()
                    ? StringComparer.OrdinalIgnoreCase
                    : StringComparer.Ordinal)
            .ToList();
    }

    private static string EnsureWritable(string folder)
    {
        try
        {
            Directory.CreateDirectory(folder);
            var probe = Path.Combine(
                folder,
                $".write-test-{Guid.NewGuid():N}");
            using var stream = new FileStream(
                probe,
                FileMode.CreateNew,
                FileAccess.Write,
                FileShare.None,
                1,
                FileOptions.DeleteOnClose);
            stream.WriteByte(1);
            return folder;
        }
        catch (Exception ex) when (
            ex is IOException or UnauthorizedAccessException)
        {
            throw new IOException(
                $"目录不可用：{ex.Message}",
                ex);
        }
    }

    private static string? FindProjectRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        for (var depth = 0; depth < 8 && directory is not null; depth++)
        {
            if (File.Exists(Path.Combine(
                    directory.FullName,
                    "ExchangeRateLite.sln")))
            {
                return directory.FullName;
            }

            directory = directory.Parent;
        }

        return null;
    }
}
