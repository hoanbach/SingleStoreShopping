using System.Windows.Controls;

namespace Supermarket.WPF.Views.Login;

public sealed class LoginSubmitButton : Button
{
    public Func<string?>? PasswordProvider { get; set; }
    public Action? AfterSubmit { get; set; }

    protected override void OnClick()
    {
        // Chỉ đưa mật khẩu vào CommandParameter trong đúng lần kích hoạt nút.
        CommandParameter = PasswordProvider?.Invoke();
        try
        {
            base.OnClick();
        }
        finally
        {
            CommandParameter = null;
            AfterSubmit?.Invoke();
        }
    }
}
