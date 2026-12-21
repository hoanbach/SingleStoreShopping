using CommunityToolkit.Mvvm.Input;
using Supermarket.Core.Interfaces;
using Supermarket.WPF.Navigation;

namespace Supermarket.WPF.ViewModels.Customer;

public sealed class CustomerShellViewModel : SessionShellViewModel
{
    private readonly ShoppingViewModel? _shopping;
    private readonly CartViewModel? _cart;
    private readonly OrderDetailViewModel? _order;
    private readonly OrderHistoryViewModel? _history;
    private readonly INavigationService _navigationService;
    private PageRoute? _loadedPage;
    private int? _loadedOrderId;
    public override object? CurrentPageViewModel => CurrentPage switch
    {
        PageRoute.CustomerShopping => _shopping,
        PageRoute.CustomerCart => _cart,
        PageRoute.CustomerHistory => _history,
        PageRoute.CustomerOrderDetail => _order,
        _ => null
    };
    public IRelayCommand ShoppingCommand { get; }
    public IRelayCommand CartCommand { get; }
    public IRelayCommand HistoryCommand { get; }

    public CustomerShellViewModel(INavigationService navigation, IDialogService dialogs, IUserSession session)
        : base(navigation, dialogs, session, AppRegion.CustomerShell)
    {
        _navigationService = navigation;
        ShoppingCommand = new RelayCommand(() => NavigateTo(PageRoute.CustomerShopping), CanNavigate);
        CartCommand = new RelayCommand(() => NavigateTo(PageRoute.CustomerCart), CanNavigate);
        HistoryCommand = new RelayCommand(() => NavigateTo(PageRoute.CustomerHistory), CanNavigate);
    }

    public CustomerShellViewModel(INavigationService navigation, IDialogService dialogs, IUserSession session,
        ShoppingViewModel shopping, CartViewModel cart, OrderDetailViewModel? order = null, OrderHistoryViewModel? history = null)
        : this(navigation, dialogs, session)
    {
        _shopping = shopping;
        _cart = cart;
        _order = order;
        _history = history;
        OnPageChanged();
    }

    protected override void OnPageChanged()
    {
        // EnterSession phát CurrentRegion rồi CurrentPage; Shell vừa tạo đã nhận route này trong constructor.
        var orderId = _navigationService.CurrentOrderId;
        if (_loadedPage == CurrentPage && _loadedOrderId == orderId) return;
        _loadedPage = CurrentPage;
        _loadedOrderId = orderId;
        if (CurrentPage == PageRoute.CustomerShopping && _shopping is not null)
            _ = _shopping.LoadAsync();
        else _shopping?.CancelPendingLoad();
        if (CurrentPage == PageRoute.CustomerCart && _cart is not null)
            _ = _cart.LoadAsync();
        else _cart?.CancelPendingLoad();
        if (CurrentPage == PageRoute.CustomerHistory && _history is not null)
            _ = _history.LoadAsync();
        else _history?.CancelPendingLoad();
        if (CurrentPage == PageRoute.CustomerOrderDetail && _order is not null) _ = _order.LoadAsync();
        else _order?.CancelPendingLoad();
    }
    protected override void OnOrderChanged() => OnPageChanged();
}
