using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Supermarket.WPF.Dialogs;

namespace Supermarket.Tests.Wpf;

[Xunit.Collection("WPF dispatcher")]
public sealed class UiResourceTests
{
    [Xunit.Fact]
    public void AppMergesDesignDictionariesInDependencyOrder()
    {
        WpfTestHost.Run(() =>
        {
            var sources = Application.Current.Resources.MergedDictionaries
                .Select(dictionary => dictionary.Source.OriginalString.Replace('\\', '/'))
                .ToArray();
            var expected = new[]
            {
                "Resources/Colors.xaml",
                "Resources/Dimensions.xaml",
                "Resources/Typography.xaml",
                "Resources/SidebarIcons.xaml",
                "Resources/ButtonStyles.xaml",
                "Resources/DialogStyles.xaml",
                "Resources/ViewTemplates.xaml"
            };

            Xunit.Assert.Equal(expected.Length, sources.Length);
            for (var index = 0; index < expected.Length; index++)
                Xunit.Assert.EndsWith(expected[index], sources[index], StringComparison.OrdinalIgnoreCase);
        });
    }

    [Xunit.Fact]
    public void ApprovedPaletteTypographyAndDimensionsResolve()
    {
        WpfTestHost.Run(() =>
        {
            Xunit.Assert.Equal("#FF162A19", Brush("PrimaryBrush").Color.ToString());
            Xunit.Assert.Equal("#FFFDF1D3", Brush("BackgroundBrush").Color.ToString());
            Xunit.Assert.Equal("#FFC5D15C", Brush("SecondaryBrush").Color.ToString());
            Xunit.Assert.Equal("#FFFF8E3F", Brush("AccentBrush").Color.ToString());
            Xunit.Assert.Equal("#FFF4E2B0", Brush("SurfaceBrush").Color.ToString());
            Xunit.Assert.Equal("Segoe UI", ((FontFamily)Application.Current.FindResource("AppFontFamily")).Source);
            Xunit.Assert.Equal(new[] { 30d, 26d, 20d, 14d, 12d },
                new[] { "FontSizeBrand", "FontSizePage", "FontSizeSection", "FontSizeBody", "FontSizeCaption" }
                    .Select(key => (double)Application.Current.FindResource(key)));
            Xunit.Assert.Equal(new[] { 4d, 8d, 12d, 16d, 24d, 32d },
                new[] { "Spacing4", "Spacing8", "Spacing12", "Spacing16", "Spacing24", "Spacing32" }
                    .Select(key => (double)Application.Current.FindResource(key)));
            Xunit.Assert.Equal(new CornerRadius(8), Application.Current.FindResource("ControlCornerRadius"));
        });
    }

    [Xunit.Fact]
    public void DialogsUseSharedStylesAndKeepDefaultCancelKeys()
    {
        WpfTestHost.Run(() =>
        {
            var confirm = new ConfirmationDialog("Xác nhận", "Tiếp tục?");
            var message = new MessageDialog("Lỗi", "Không thể thực hiện.");
            try
            {
                var confirmGrid = Xunit.Assert.IsType<Grid>(confirm.Content);
                var actions = Xunit.Assert.Single(confirmGrid.Children.OfType<StackPanel>());
                var buttons = actions.Children.OfType<Button>().ToArray();
                Xunit.Assert.Equal(2, buttons.Length);
                Xunit.Assert.True(buttons[0].IsCancel);
                Xunit.Assert.True(buttons[1].IsDefault);
                Xunit.Assert.Same(Application.Current.FindResource("SecondaryButtonStyle"), buttons[0].Style);
                Xunit.Assert.Same(Application.Current.FindResource("PrimaryButtonStyle"), buttons[1].Style);
                Xunit.Assert.Same(Application.Current.FindResource("DialogWindowStyle"), confirm.Style);
                Xunit.Assert.Same(Application.Current.FindResource("DialogMessageTextStyle"),
                    Xunit.Assert.Single(confirmGrid.Children.OfType<TextBlock>()).Style);

                var messageGrid = Xunit.Assert.IsType<Grid>(message.Content);
                var close = Xunit.Assert.Single(messageGrid.Children.OfType<Button>());
                Xunit.Assert.True(close.IsDefault);
                Xunit.Assert.True(close.IsCancel);
                Xunit.Assert.Same(Application.Current.FindResource("PrimaryButtonStyle"), close.Style);
                Xunit.Assert.Same(Application.Current.FindResource("DialogWindowStyle"), message.Style);
                Xunit.Assert.Same(Application.Current.FindResource("ErrorDialogMessageTextStyle"),
                    Xunit.Assert.Single(messageGrid.Children.OfType<TextBlock>()).Style);
            }
            finally
            {
                confirm.Close();
                message.Close();
            }
        });
    }

    [Xunit.Fact]
    public void ButtonStyleKeepsKeyboardFocusAndDefinesInteractionStates()
    {
        WpfTestHost.Run(() =>
        {
            foreach (var styleKey in new[] { "PrimaryButtonStyle", "SecondaryButtonStyle" })
            {
                var style = (Style)Application.Current.FindResource(styleKey);
                var button = new Button { Content = "Thao tác", Style = style };
                Xunit.Assert.NotNull(button.FocusVisualStyle);
                Xunit.Assert.True(button.MinHeight >= 36);
                Xunit.Assert.Contains(style.Triggers.OfType<Trigger>(), trigger => trigger.Property == UIElement.IsMouseOverProperty);
                Xunit.Assert.Contains(style.Triggers.OfType<Trigger>(), trigger => trigger.Property == Button.IsPressedProperty);

                button.IsEnabled = false;
                button.ApplyTemplate();
                var chrome = Xunit.Assert.IsType<Border>(button.Template.FindName("Chrome", button));
                Xunit.Assert.Equal(Brush("DisabledBackgroundBrush").Color,
                    Xunit.Assert.IsType<SolidColorBrush>(chrome.Background).Color);
                Xunit.Assert.Equal(Brush("DisabledForegroundBrush").Color,
                    Xunit.Assert.IsType<SolidColorBrush>(button.Foreground).Color);
            }
        });
    }

    [Xunit.Fact]
    public void TextAndFocusColorsMeetContrastTargetsOnDialogBackground()
    {
        WpfTestHost.Run(() =>
        {
            var background = Brush("BackgroundBrush").Color;
            Xunit.Assert.True(Contrast(Brush("PrimaryBrush").Color, background) >= 4.5);
            Xunit.Assert.True(Contrast(Brush("ErrorBrush").Color, background) >= 4.5);
            Xunit.Assert.True(Contrast(Brush("BackgroundBrush").Color, Brush("PrimaryBrush").Color) >= 4.5);
            Xunit.Assert.True(Contrast(Brush("DisabledForegroundBrush").Color,
                Brush("DisabledBackgroundBrush").Color) >= 4.5);
            Xunit.Assert.True(Contrast(Brush("FocusBrush").Color, background) >= 3);
            Xunit.Assert.True(Contrast(Brush("BorderBrush").Color, background) >= 3);
        });
    }

    private static SolidColorBrush Brush(string key) =>
        Xunit.Assert.IsType<SolidColorBrush>(Application.Current.FindResource(key));

    private static double Contrast(Color left, Color right)
    {
        static double Luminance(Color color)
        {
            static double Channel(byte value)
            {
                var normalized = value / 255d;
                return normalized <= 0.04045 ? normalized / 12.92 : Math.Pow((normalized + 0.055) / 1.055, 2.4);
            }

            return 0.2126 * Channel(color.R) + 0.7152 * Channel(color.G) + 0.0722 * Channel(color.B);
        }

        var brighter = Math.Max(Luminance(left), Luminance(right));
        var darker = Math.Min(Luminance(left), Luminance(right));
        return (brighter + 0.05) / (darker + 0.05);
    }
}
