using System.Collections.ObjectModel;
using System.Windows.Input;
using CommunityToolkit.Mvvm.Input;
using ExchangeRateLite.Library.Models;
using ExchangeRateLite.Library.Services;

namespace ExchangeRateLite.Library.ViewModels;

public sealed class MainViewModel : ViewModelBase
{
    private readonly IMenuNavigationService _menuNavigationService;
    private ViewModelBase? _content;
    private MenuItemViewModel? _selectedMenuItem;
    private string _title = "汇率换算";

    public MainViewModel(IMenuNavigationService menuNavigationService)
    {
        _menuNavigationService = menuNavigationService;
        MenuItems =
        [
            NewMenu(MenuNavigationConstant.ConverterView, "汇率换算", "↔"),
            NewMenu(MenuNavigationConstant.RateBoardView, "汇率看板", "▦"),
            NewMenu(MenuNavigationConstant.ReverseSearchView, "汇率侦探", "◎"),
            NewMenu(MenuNavigationConstant.ComparisonView, "多币种对比", "≋"),
            NewMenu(MenuNavigationConstant.MultiCurrencyCartView, "多币种购物车", "▣"),
            NewMenu(MenuNavigationConstant.WatchlistView, "常用货币对", "★"),
            NewMenu(MenuNavigationConstant.HistoryView, "换算历史", "↺"),
            NewMenu(MenuNavigationConstant.SettingsView, "设置", "⚙")
        ];

        NavigateMenuCommand = new RelayCommand<MenuItemViewModel>(NavigateMenu);
        GoBackCommand = new RelayCommand(GoBack);
    }

    public ObservableCollection<MenuItemViewModel> MenuItems { get; }

    public ObservableCollection<ViewModelBase> ContentStack { get; } = [];

    public ViewModelBase? Content
    {
        get => _content;
        private set => SetProperty(ref _content, value);
    }

    public MenuItemViewModel? SelectedMenuItem
    {
        get => _selectedMenuItem;
        private set => SetProperty(ref _selectedMenuItem, value);
    }

    public string Title
    {
        get => _title;
        private set => SetProperty(ref _title, value);
    }

    public bool CanGoBack => ContentStack.Count > 1;

    public ICommand NavigateMenuCommand { get; }

    public ICommand GoBackCommand { get; }

    public void NavigateMenu(MenuItemViewModel? item)
    {
        if (item is null)
        {
            return;
        }

        _menuNavigationService.NavigateTo(item.View);
    }

    public void PushContent(ViewModelBase content)
    {
        Content?.CancelPendingOperations();
        ContentStack.Insert(0, content);
        Content = content;
        Title = content.HeaderTitle;
        OnPropertyChanged(nameof(CanGoBack));
    }

    public void SetMenuAndContent(string view, ViewModelBase content)
    {
        foreach (var item in ContentStack)
        {
            item.CancelPendingOperations();
        }

        ContentStack.Clear();
        PushContent(content);
        SelectedMenuItem = MenuItems.FirstOrDefault(p => p.View == view);
        UpdateSelection();
        Title = SelectedMenuItem?.Name ?? "Exchange Rate Lite";
        OnPropertyChanged(nameof(CanGoBack));
    }

    public void GoBack()
    {
        if (ContentStack.Count <= 1)
        {
            return;
        }

        Content?.CancelPendingOperations();
        ContentStack.RemoveAt(0);
        Content = ContentStack[0];
        Title = Content.HeaderTitle;
        OnPropertyChanged(nameof(CanGoBack));
    }

    private void UpdateSelection()
    {
        foreach (var item in MenuItems)
        {
            item.IsSelected = ReferenceEquals(item, SelectedMenuItem);
        }
    }

    private static MenuItemViewModel NewMenu(string view, string name, string glyph) =>
        new() { View = view, Name = name, Glyph = glyph };
}
