using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace Supermarket.WPF.Views.Login;

public partial class LoginView : UserControl
{
    public LoginView()
    {
        InitializeComponent();
        LoginButton.PasswordProvider = () => ShowPasswordToggle.IsChecked == true
            ? VisiblePassword.Text
            : HiddenPassword.Password;
        LoginButton.AfterSubmit = ClearPasswordFields;
    }

    private void ShowPasswordToggle_Checked(object sender, RoutedEventArgs e)
    {
        VisiblePassword.Text = HiddenPassword.Password;
        HiddenPassword.Clear();
        HiddenPassword.Visibility = Visibility.Collapsed;
        VisiblePassword.Visibility = Visibility.Visible;
        EyeSlash.Visibility = Visibility.Visible;
        ShowPasswordToggle.ToolTip = "Ẩn mật khẩu";
        AutomationProperties.SetName(ShowPasswordToggle, "Ẩn mật khẩu");
        VisiblePassword.Focus();
        VisiblePassword.CaretIndex = VisiblePassword.Text.Length;
    }

    private void ShowPasswordToggle_Unchecked(object sender, RoutedEventArgs e)
    {
        HiddenPassword.Password = VisiblePassword.Text;
        VisiblePassword.Clear();
        VisiblePassword.Visibility = Visibility.Collapsed;
        HiddenPassword.Visibility = Visibility.Visible;
        EyeSlash.Visibility = Visibility.Collapsed;
        ShowPasswordToggle.ToolTip = "Hiện mật khẩu";
        AutomationProperties.SetName(ShowPasswordToggle, "Hiện mật khẩu");
        if (IsLoaded) HiddenPassword.Focus();
    }

    private void LoginView_Unloaded(object sender, RoutedEventArgs e)
    {
        // View của phiên cũ rời màn hình thì xóa mật khẩu khỏi các control.
        ClearPasswordFields();
    }

    private void ClearPasswordFields()
    {
        // Xóa ngay sau Submit; Unloaded có thể đến sau khi Navigation đổi Shell.
        HiddenPassword.Clear();
        VisiblePassword.Clear();
        ShowPasswordToggle.IsChecked = false;
    }
}
