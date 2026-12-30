using System.Text.Json;
using ExchangeRateLite.Library.Models;

namespace ExchangeRateLite.Library.Services;

public sealed class FilePreferenceStorage : IPreferenceStorage
{
    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        WriteIndented = true
    };

    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly IAppPathProvider _paths;
    private readonly IAppLogger? _logger;

    public FilePreferenceStorage(
        IAppPathProvider paths,
        IAppLogger? logger = null)
    {
        _paths = paths;
        _logger = logger;
    }

    private string FilePath => _paths.GetLocalFilePath("preferences.json");

    public async Task<AppPreferences> GetPreferencesAsync(
        CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            if (!File.Exists(FilePath))
            {
                return new AppPreferences();
            }

            try
            {
                var json = await File.ReadAllTextAsync(
                    FilePath,
                    cancellationToken);
                return JsonSerializer.Deserialize<AppPreferences>(
                           json,
                           SerializerOptions)
                       ?? new AppPreferences();
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                _ = _logger?.ErrorAsync(
                    "FilePreferenceStorage.ReadPreferences",
                    ex);
                return new AppPreferences();
            }
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task SavePreferencesAsync(
        AppPreferences preferences,
        CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);
        var temporaryPath = $"{FilePath}.tmp";
        try
        {
            await File.WriteAllTextAsync(
                temporaryPath,
                JsonSerializer.Serialize(preferences, SerializerOptions),
                cancellationToken);
            File.Move(temporaryPath, FilePath, true);
        }
        finally
        {
            if (File.Exists(temporaryPath))
            {
                try
                {
                    File.Delete(temporaryPath);
                }
                catch (IOException)
                {
                }
                catch (UnauthorizedAccessException)
                {
                }
            }

            _gate.Release();
        }
    }
}
