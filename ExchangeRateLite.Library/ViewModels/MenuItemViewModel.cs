using CommunityToolkit.Mvvm.ComponentModel;

namespace ExchangeRateLite.Library.ViewModels;

public sealed class MenuItemViewModel : ObservableObject
{
    private bool _isSelected;

    public required string View { get; init; }

    public required string Name { get; init; }

    public required string Glyph { get; init; }

    public bool IsSelected
    {
        get => _isSelected;
        set => SetProperty(ref _isSelected, value);
    }
}
