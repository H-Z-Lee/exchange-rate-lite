using System.Windows.Input;
using Avalonia;
using Avalonia.Controls;
using CommunityToolkit.Mvvm.Input;

namespace ExchangeRateLite.Behaviors;

public sealed class SelectionChangedCommandBehavior
{
    public static readonly AttachedProperty<ICommand?> CommandProperty =
        AvaloniaProperty.RegisterAttached<SelectionChangedCommandBehavior, ComboBox, ICommand?>(
            "Command");

    static SelectionChangedCommandBehavior()
    {
        CommandProperty.Changed.AddClassHandler<ComboBox>(
            (comboBox, _) => Attach(comboBox));
    }

    public static void SetCommand(ComboBox comboBox, ICommand? value) =>
        comboBox.SetValue(CommandProperty, value);

    public static ICommand? GetCommand(ComboBox comboBox) =>
        comboBox.GetValue(CommandProperty);

    private static void Attach(ComboBox comboBox)
    {
        comboBox.SelectionChanged -= OnSelectionChanged;
        comboBox.SelectionChanged += OnSelectionChanged;
    }

    private static async void OnSelectionChanged(
        object? sender,
        SelectionChangedEventArgs e)
    {
        if (sender is not ComboBox comboBox)
        {
            return;
        }

        var command = GetCommand(comboBox);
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
                "SelectionChangedCommandBehavior",
                ex);
        }
    }
}
