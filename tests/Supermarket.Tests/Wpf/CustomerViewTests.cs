using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using Supermarket.Core.DTOs;
using Supermarket.WPF.Dialogs;
using Supermarket.WPF.Images;
using Supermarket.WPF.ViewModels.Customer;
using Supermarket.WPF.Views.Customer;

namespace Supermarket.Tests.Wpf;

[Xunit.Collection("WPF dispatcher")]
public sealed class CustomerViewTests
{
    [Xunit.Fact]
    public void ShoppingCartAndDetailXamlLoadWithoutProductImages()
    {
        WpfTestHost.Run(() =>
        {
            var shopping = new ShoppingView();
            var cart = new CartView();
            Xunit.Assert.NotNull(shopping.Content);
            Xunit.Assert.NotNull(cart.Content);
            Xunit.Assert.IsType<Border>(shopping.FindName("ShoppingBanner"));
            Xunit.Assert.IsType<Border>(shopping.FindName("ShoppingCartPanel"));
            Xunit.Assert.IsType<TextBox>(shopping.FindName("SearchBox"));
            var banner = Xunit.Assert.IsType<Image>(shopping.FindName("ShoppingBannerImage"));
            Xunit.Assert.True(banner.Source.Width > 0 && banner.Source.Height > 0);
            var bannerResource = Application.GetResourceStream(new Uri(
                "pack://application:,,,/Supermarket.WPF;component/Assets/Customer/shopping-banner.jpg"));
            Xunit.Assert.NotNull(bannerResource);
            using var bannerStream = bannerResource.Stream;
            var preview = Xunit.Assert.IsType<ItemsControl>(shopping.FindName("CartPreviewList"));
            Xunit.Assert.NotNull(BindingOperations.GetBindingExpression(preview, ItemsControl.ItemsSourceProperty));

            var product = new ShoppingProduct(7, 2, "Rau củ", "Cà rốt", 12000m, 3, null);
            var vm = new ProductDetailViewModel(product);
            var detail = new ProductDetailDialog(vm);
            Xunit.Assert.Same(vm, detail.DataContext);
            Xunit.Assert.True(Xunit.Assert.IsType<Button>(detail.FindName("AddButton")).IsEnabled);
            vm.IncreaseCommand.Execute(null);
            Xunit.Assert.Equal(2, vm.Quantity);
            vm.IncreaseCommand.Execute(null);
            Xunit.Assert.Equal(3, vm.Quantity);
            Xunit.Assert.False(vm.IncreaseCommand.CanExecute(null));
            Xunit.Assert.Equal(36000m, vm.Total);

            var missingImage = new StoredImageConverter().Convert(null!, typeof(object), null!, CultureInfo.InvariantCulture);
            Xunit.Assert.Same(DependencyProperty.UnsetValue, missingImage);
            var emptyDetail = new ProductDetailDialog(new ProductDetailViewModel(product with { StockQuantity = 0 }));
            Xunit.Assert.False(Xunit.Assert.IsType<Button>(emptyDetail.FindName("AddButton")).IsEnabled);
        });
    }
}
