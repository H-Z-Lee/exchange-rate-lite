using System.Windows.Input;
using Avalonia;
using Avalonia.Controls;
using CommunityToolkit.Mvvm.Input;

namespace ExchangeRateLite.Behaviors;

public sealed class LoadCommandBehavior
{
    public static readonly AttachedProperty<ICommand?> CommandProperty =
        AvaloniaProperty.RegisterAttached<LoadCommandBehavior, Control, ICommand?>(
            "Command");

    static LoadCommandBehavior()
    {
        CommandProperty.Changed.AddClassHandler<Control>(
            (control, _) => Attach(control));
    }

    public static void SetCommand(Control control, ICommand? value) =>
        control.SetValue(CommandProperty, value);

    public static ICommand? GetCommand(Control control) =>
        control.GetValue(CommandProperty);

    private static void Attach(Control control)
    {
        control.Loaded -= OnLoaded;
        control.Loaded += OnLoaded;
    }

    private static async void OnLoaded(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (sender is not Control control)
        {
            return;
        }

        var command = GetCommand(control);
        if (command is null || !command.CanExecute(null))
        {
            return;
        }

        try
        {
            if (command is IAsyncRelayCommand asyncCommand)
            {
                await asyncCommand.ExecuteAsync(null);
                return;
            }

            command.Execute(null);
        }
        catch (Exception ex)
        {
            global::ExchangeRateLite.App.ReportException(
                "LoadCommandBehavior",
                ex);
        }
    }
}
