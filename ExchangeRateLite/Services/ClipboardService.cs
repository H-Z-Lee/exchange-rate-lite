using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Input.Platform;
using ExchangeRateLite.Library.Services;

namespace ExchangeRateLite.Services;

public sealed class ClipboardService : IClipboardService
{
    public async Task<bool> SetTextAsync(string text)
    {
        var window =
            (Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)
            ?.MainWindow;
        if (window?.Clipboard is not null)
        {
            await window.Clipboard.SetTextAsync(text);
            return true;
        }

        return false;
    }
}
