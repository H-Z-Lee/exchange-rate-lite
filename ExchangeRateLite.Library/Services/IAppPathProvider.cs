namespace ExchangeRateLite.Library.Services;

public interface IAppPathProvider
{
    string LocalFolder { get; }

    string GetLocalFilePath(string fileName);

    IReadOnlyList<string> GetLegacyLocalFilePaths(string fileName);
}
