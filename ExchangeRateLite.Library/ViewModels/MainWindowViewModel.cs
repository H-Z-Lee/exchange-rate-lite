using System.Windows.Input;
using CommunityToolkit.Mvvm.Input;
using ExchangeRateLite.Library.Services;

namespace ExchangeRateLite.Library.ViewModels;

public sealed class MainWindowViewModel : ViewModelBase
{
    private readonly IRootNavigationService _rootNavigationService;
    private ViewModelBase? _content;

    public MainWindowViewModel(IRootNavigationService rootNavigationService)
    {
        _rootNavigationService = rootNavigationService;
        OnInitializedCommand = new RelayCommand(OnInitialized);
    }

    public ViewModelBase? Content
    {
        get => _content;
        set
        {
            if (ReferenceEquals(_content, value))
            {
                return;
            }

            _content?.CancelPendingOperations();
            SetProperty(ref _content, value);
        }
    }

    public ICommand OnInitializedCommand { get; }

    public void OnInitialized() =>
        _rootNavigationService.NavigateTo(RootNavigationConstant.InitializationView);
}
