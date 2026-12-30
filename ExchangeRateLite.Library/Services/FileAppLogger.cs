using System.Globalization;

namespace ExchangeRateLite.Library.Services;

public sealed class FileAppLogger : IAppLogger
{
    private readonly IAppPathProvider _paths;
    private readonly SemaphoreSlim _gate = new(1, 1);

    public FileAppLogger(IAppPathProvider paths)
    {
        _paths = paths;
    }

    public async Task ErrorAsync(string context, Exception exception)
    {
        await _gate.WaitAsync();
        try
        {
            var line = string.Format(
                CultureInfo.InvariantCulture,
                "{0:O} [{1}] {2}{3}{4}",
                DateTimeOffset.Now,
                context,
                exception.GetType().Name,
                Environment.NewLine,
                exception);
            await File.AppendAllTextAsync(
                _paths.GetLocalFilePath("app.log"),
                line + Environment.NewLine);
        }
        catch
        {
            // Logging must never hide the original application failure.
        }
        finally
        {
            _gate.Release();
        }
    }
}
