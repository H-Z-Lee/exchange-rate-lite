using System.Collections.Generic;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using ExchangeRateLite.Library.ViewModels;

namespace ExchangeRateLite;

public sealed class ViewLocator : IDataTemplate
{
    public Control Build(object? data)
    {
        if (data is null)
        {
            return new TextBlock { Text = "没有可显示的内容" };
        }

        var name = data.GetType().FullName!
            .Replace("ViewModel", "View", StringComparison.Ordinal)
            .Replace("ExchangeRateLite.Library.", "ExchangeRateLite.");
        var type = Type.GetType(name);
        if (type is null)
        {
            return new TextBlock { Text = $"Not Found: {name}" };
        }

        var control = (Control)Activator.CreateInstance(type)!;
        control.DataContext = data;
        return control;
    }

    public bool Match(object? data) => data is ViewModelBase;
}
