using System.ComponentModel;

namespace Supermarket.WPF.Navigation;

public interface INavigationService : INotifyPropertyChanged
{
    AppRegion CurrentRegion { get; }
    PageRoute? CurrentPage { get; }
    int? CurrentOrderId { get; }
    bool CanGoBack { get; }

    void EnterSession();
    void NavigateTo(PageRoute page, int? orderId = null);
    void GoBack();
    void ResetToLogin();
}
