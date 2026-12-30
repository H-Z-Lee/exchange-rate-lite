using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using ExchangeRateLite.Library.Services;
using ExchangeRateLite.Views;

namespace ExchangeRateLite;

public partial class App : Application
{
    private static IAppLogger? _logger;

    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        var locator = Resources[nameof(ServiceLocator)] as ServiceLocator;
        _logger = locator?.Logger;
        AppDomain.CurrentDomain.UnhandledException += (_, eventArgs) =>
        {
            if (eventArgs.ExceptionObject is Exception exception)
            {
                ReportException("AppDomain.UnhandledException", exception);
            }
        };
        TaskScheduler.UnobservedTaskException += (_, eventArgs) =>
        {
            ReportException(
                "TaskScheduler.UnobservedTaskException",
                eventArgs.Exception);
            eventArgs.SetObserved();
        };

        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            if (locator is null)
            {
                throw new InvalidOperationException(
                    "应用服务容器未初始化。");
            }

            desktop.MainWindow = new MainWindow
            {
                DataContext = locator.MainWindowViewModel,
                Icon = CreateApplicationIcon()
            };
        }

        base.OnFrameworkInitializationCompleted();
    }

    public static void ReportException(string context, Exception exception)
    {
        System.Diagnostics.Trace.TraceError(
            "{0}: {1}",
            context,
            exception);
        _ = _logger?.ErrorAsync(context, exception);
    }

    private static WindowIcon CreateApplicationIcon()
    {
        var bitmap = new RenderTargetBitmap(new PixelSize(64, 64));
        using (var context = bitmap.CreateDrawingContext())
        {
            var background = Brush.Parse("#315EFB");
            var foreground = Brushes.White;
            var pen = new Pen(foreground, 4);
            context.DrawRectangle(
                background,
                null,
                new Rect(0, 0, 64, 64),
                15,
                15);
            context.DrawLine(pen, new Point(44, 25), new Point(20, 25));
            context.DrawLine(pen, new Point(20, 25), new Point(27, 18));
            context.DrawLine(pen, new Point(20, 25), new Point(27, 32));
            context.DrawLine(pen, new Point(20, 39), new Point(44, 39));
            context.DrawLine(pen, new Point(44, 39), new Point(37, 32));
            context.DrawLine(pen, new Point(44, 39), new Point(37, 46));
        }

        return new WindowIcon(bitmap);
    }
}
