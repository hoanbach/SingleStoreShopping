using System.ComponentModel;
using System.Windows;
using Supermarket.WPF.ViewModels.Customer;

namespace Supermarket.WPF.Dialogs;

public partial class CheckoutDialog : Window
{
    private readonly CheckoutViewModel _viewModel;
    private bool _closeRequested;
    public CheckoutDialog(CheckoutViewModel viewModel)
    {
        InitializeComponent(); _viewModel = viewModel; DataContext = viewModel;
        Loaded += OnLoaded; Closing += OnClosing; Closed += OnClosed;
        _viewModel.PropertyChanged += OnViewModelChanged;
    }
    private async void OnLoaded(object sender, RoutedEventArgs e) => await _viewModel.LoadAsync();
    private void Close_Click(object sender, RoutedEventArgs e) => Close();
    private void OnClosing(object? sender, CancelEventArgs e)
    {
        if (!_viewModel.IsBusy) return;
        // Đóng UI không được coi là rollback: đợi COMMIT/đối soát kết thúc rồi mới giải phóng dialog.
        e.Cancel = true; _closeRequested = true; _viewModel.CancelPending();
    }
    private void OnViewModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (_closeRequested && e.PropertyName == nameof(CheckoutViewModel.IsBusy) && !_viewModel.IsBusy)
            Dispatcher.BeginInvoke(new Action(Close));
    }
    private void OnClosed(object? sender, EventArgs e)
    {
        _viewModel.PropertyChanged -= OnViewModelChanged; _viewModel.Dispose();
        Loaded -= OnLoaded; Closing -= OnClosing; Closed -= OnClosed;
    }
}
