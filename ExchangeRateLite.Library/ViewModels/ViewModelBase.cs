using CommunityToolkit.Mvvm.ComponentModel;

namespace ExchangeRateLite.Library.ViewModels;

public abstract class ViewModelBase : ObservableObject
{
    private bool _isBusy;
    private string _errorMessage = string.Empty;
    private string _statusText = string.Empty;
    private readonly object _operationGate = new();
    private PageOperation? _operation;

    public bool IsBusy
    {
        get => _isBusy;
        protected set
        {
            if (SetProperty(ref _isBusy, value))
            {
                OnPropertyChanged(nameof(IsNotBusy));
            }
        }
    }

    public bool IsNotBusy => !IsBusy;

    public string ErrorMessage
    {
        get => _errorMessage;
        protected set
        {
            if (SetProperty(ref _errorMessage, value))
            {
                OnPropertyChanged(nameof(HasError));
            }
        }
    }

    public bool HasError => !string.IsNullOrWhiteSpace(ErrorMessage);

    public string StatusText
    {
        get => _statusText;
        protected set => SetProperty(ref _statusText, value);
    }

    public virtual string HeaderDataInfo => string.Empty;

    public virtual string HeaderTitle => "Exchange Rate Lite";

    public virtual void SetParameter(object? parameter)
    {
    }

    public void CancelPendingOperations()
    {
        lock (_operationGate)
        {
            _operation?.Cancel();
            _operation = null;
        }
    }

    protected PageOperation BeginOperation()
    {
        lock (_operationGate)
        {
            _operation?.Cancel();
            _operation = new PageOperation();
            return _operation;
        }
    }

    protected ValueTask CompleteOperationAsync(PageOperation operation)
    {
        lock (_operationGate)
        {
            if (ReferenceEquals(_operation, operation))
            {
                _operation = null;
            }
        }

        return operation.DisposeAsync();
    }

    protected void ClearError() => ErrorMessage = string.Empty;

    protected sealed class PageOperation
    {
        private readonly CancellationTokenSource _source = new();
        private Task _cancellation = Task.CompletedTask;

        public CancellationToken Token => _source.Token;

        public bool IsCancellationRequested => _source.IsCancellationRequested;

        internal void Cancel() => _cancellation = _source.CancelAsync();

        internal async ValueTask DisposeAsync()
        {
            try
            {
                await _cancellation.ConfigureAwait(false);
            }
            finally
            {
                _source.Dispose();
            }
        }
    }
}
