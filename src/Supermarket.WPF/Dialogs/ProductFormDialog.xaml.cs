using System.IO;
using System.Windows;
using Microsoft.Win32;
using Supermarket.Core.Models;
using Supermarket.WPF.Images;
using Supermarket.WPF.ViewModels.Admin;

namespace Supermarket.WPF.Dialogs;

public partial class ProductFormDialog : Window
{
    private readonly CancellationTokenSource _closeToken = new();
    public Product? ProductResult { get; private set; }

    public ProductFormDialog(ProductFormViewModel viewModel)
    {
        DataContext = viewModel ?? throw new ArgumentNullException(nameof(viewModel));
        InitializeComponent();
        Closed += (_, _) => _closeToken.Cancel();
    }

    private async void ChooseImage_Click(object sender, RoutedEventArgs e)
    {
        var picker = new OpenFileDialog
        {
            Title = "Chọn ảnh sản phẩm",
            Filter = "Ảnh sản phẩm (*.jpg;*.jpeg;*.png;*.webp)|*.jpg;*.jpeg;*.png;*.webp"
        };
        if (picker.ShowDialog(this) != true) return;
        ChooseImageButton.IsEnabled = false;
        SaveButton.IsEnabled = false;
        try
        {
            var bytes = await ProductImageProcessor.PrepareAsync(picker.FileName, _closeToken.Token);
            if (!_closeToken.IsCancellationRequested)
                ((ProductFormViewModel)DataContext).SetImage(bytes);
        }
        catch (OperationCanceledException) when (_closeToken.IsCancellationRequested) { }
        catch (Exception ex) when (ex is ArgumentException or InvalidDataException or NotSupportedException
                                   or IOException or UnauthorizedAccessException)
        {
            MessageBox.Show(this, ex.Message, "Ảnh không hợp lệ", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        finally
        {
            if (!_closeToken.IsCancellationRequested)
            {
                ChooseImageButton.IsEnabled = true;
                SaveButton.IsEnabled = true;
            }
        }
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        if (((ProductFormViewModel)DataContext).TryBuildProduct(out var product))
        {
            ProductResult = product;
            DialogResult = true;
        }
    }

    private void Cancel_Click(object sender, RoutedEventArgs e) => DialogResult = false;
}
