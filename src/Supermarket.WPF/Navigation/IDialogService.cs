namespace Supermarket.WPF.Navigation;

public interface IDialogService
{
    bool Confirm(string title, string message);
    void ShowError(string title, string message);
    void CloseOpenDialogs();
}
