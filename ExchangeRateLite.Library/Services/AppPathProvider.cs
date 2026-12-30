using ExchangeRateLite.Library.Helpers;

namespace ExchangeRateLite.Library.Services;

public sealed class AppPathProvider : IAppPathProvider
{
    public string LocalFolder => PathHelper.LocalFolder;

    public string GetLocalFilePath(string fileName) =>
        PathHelper.GetLocalFilePath(fileName);

    public IReadOnlyList<string> GetLegacyLocalFilePaths(string fileName) =>
        PathHelper.GetLegacyLocalFilePaths(fileName);
}
