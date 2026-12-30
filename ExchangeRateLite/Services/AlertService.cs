using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Layout;
using Avalonia.Media;
using ExchangeRateLite.Library.Services;

namespace ExchangeRateLite.Services;

public sealed class AlertService : IAlertService
{
    public async Task<bool> ConfirmAsync(string title, string message)
    {
        var owner = GetOwner();
        if (owner is null)
        {
            return false;
        }

        var window = BuildWindow(title, message);
        var panel = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Spacing = 8
        };
        var cancel = new Button { Content = "取消", MinWidth = 80 };
        var confirm = new Button { Content = "确定", MinWidth = 80 };
        cancel.Click += (_, _) => window.Close(false);
        confirm.Click += (_, _) => window.Close(true);
        panel.Children.Add(cancel);
        panel.Children.Add(confirm);
        ((StackPanel)window.Content!).Children.Add(panel);
        return await window.ShowDialog<bool>(owner);
    }

    private static Window BuildWindow(string title, string message) => new()
    {
        Title = title,
        Width = 420,
        SizeToContent = SizeToContent.Height,
        CanResize = false,
        WindowStartupLocation = WindowStartupLocation.CenterOwner,
        Content = new StackPanel
        {
            Margin = new Thickness(24),
            Spacing = 18,
            Children =
            {
                new TextBlock
                {
                    Text = message,
                    TextWrapping = TextWrapping.Wrap,
                    FontSize = 15,
                    Foreground = Brush.Parse("#253047")
                }
            }
        }
    };

    private static Window? GetOwner() =>
        (Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)
        ?.MainWindow;
}
