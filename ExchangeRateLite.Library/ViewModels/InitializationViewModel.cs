using System.Windows.Input;
using CommunityToolkit.Mvvm.Input;
using ExchangeRateLite.Library.Helpers;
using ExchangeRateLite.Library.Services;

namespace ExchangeRateLite.Library.ViewModels;

public sealed class InitializationViewModel : ViewModelBase
{
    private readonly IApplicationInitializationService _initializationService;
    private readonly IRootNavigationService _rootNavigationService;
    private readonly IMenuNavigationService _menuNavigationService;
    private readonly IDateTimeProvider _clock;
    private bool _isInitialized;
    private string _currentStepText = string.Empty;
    private string _lastAttemptText = string.Empty;
    private string _cacheSummary = string.Empty;
    private string _warningMessage = string.Empty;

    public InitializationViewModel(
        IApplicationInitializationService initializationService,
        IRootNavigationService rootNavigationService,
        IMenuNavigationService menuNavigationService,
        IDateTimeProvider clock)
    {
        _initializationService = initializationService;
        _rootNavigationService = rootNavigationService;
        _menuNavigationService = menuNavigationService;
        _clock = clock;
        InitializeCommand = new AsyncRelayCommand(InitializeAsync);
        RetryCommand = new AsyncRelayCommand(InitializeAsync);
        ContinueCommand = new RelayCommand(OpenMain);
    }

    public IAsyncRelayCommand InitializeCommand { get; }

    public IAsyncRelayCommand RetryCommand { get; }

    public IRelayCommand ContinueCommand { get; }

    public bool IsInitialized
    {
        get => _isInitialized;
        private set => SetProperty(ref _isInitialized, value);
    }

    public string CurrentStepText
    {
        get => _currentStepText;
        private set => SetProperty(ref _currentStepText, value);
    }

    public string LastAttemptText
    {
        get => _lastAttemptText;
        private set => SetProperty(ref _lastAttemptText, value);
    }

    public string CacheSummary
    {
        get => _cacheSummary;
        private set => SetProperty(ref _cacheSummary, value);
    }

    public string WarningMessage
    {
        get => _warningMessage;
        private set
        {
            if (SetProperty(ref _warningMessage, value))
            {
                OnPropertyChanged(nameof(HasWarning));
            }
        }
    }

    public bool HasWarning => !string.IsNullOrWhiteSpace(WarningMessage);

    public async Task InitializeAsync()
    {
        if (IsBusy || IsInitialized)
        {
            return;
        }

        IsBusy = true;
        var operation = BeginOperation();
        ClearError();
        LastAttemptText = $"最后尝试 {FormattingHelper.FormatDateTime(_clock.Now)}";
        CurrentStepText = "正在准备初始化";
        StatusText = "正在准备币种目录和汇率数据…";
        try
        {
            var result = await _initializationService.InitializeAsync(
                step => CurrentStepText = step,
                operation.Token);
            operation.Token.ThrowIfCancellationRequested();
            if (!result.Success)
            {
                ErrorMessage = result.Message;
                CurrentStepText = "初始化未完成";
                StatusText = "初始化未完成";
                return;
            }

            IsInitialized = true;
            CurrentStepText = "初始化完成";
            CacheSummary = result.CacheSummary;
            WarningMessage = result.WarningMessage;
            StatusText = HasWarning
                ? $"{result.Message} 部分旧数据未能迁移。"
                : result.Message;
            if (!HasWarning)
            {
                OpenMain();
            }
        }
        catch (OperationCanceledException) when (operation.IsCancellationRequested)
        {
        }
        catch (Exception ex)
        {
            ErrorMessage = $"初始化失败：{ex.Message}";
            StatusText = "初始化未完成";
        }
        finally
        {
            IsBusy = false;
            await CompleteOperationAsync(operation);
        }
    }

    private void OpenMain()
    {
        _rootNavigationService.NavigateTo(RootNavigationConstant.MainView);
        _menuNavigationService.NavigateTo(MenuNavigationConstant.ConverterView);
    }
}
