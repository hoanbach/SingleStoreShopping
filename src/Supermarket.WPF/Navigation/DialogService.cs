using System.Windows;
using Supermarket.Core.Interfaces;
using Supermarket.WPF.Dialogs;

namespace Supermarket.WPF.Navigation;

public sealed class DialogService : IDialogService
{
    private readonly IUserSession _session;
    private readonly Func<Window?> _ownerProvider;
    private Window? _activeDialog;
    private int _closeGeneration;

    public DialogService(IUserSession session, Func<Window?> ownerProvider)
    {
        _session = session ?? throw new ArgumentNullException(nameof(session));
        _ownerProvider = ownerProvider ?? throw new ArgumentNullException(nameof(ownerProvider));
    }

    public bool Confirm(string title, string message)
    {
        var owner = PrepareOwner(title, message);
        var user = _session.CurrentUser;
        var generation = _closeGeneration;
        var dialog = new ConfirmationDialog(title, message) { Owner = owner };
        return ShowModal(dialog) == true && generation == _closeGeneration &&
            ReferenceEquals(user, _session.CurrentUser);
    }

    public void ShowError(string title, string message)
    {
        var owner = PrepareOwner(title, message);
        var dialog = new MessageDialog(title, message) { Owner = owner };
        ShowModal(dialog);
    }

    public void CloseOpenDialogs()
    {
        if (_activeDialog is null)
            return;

        EnsureUiThread(_activeDialog);
        _closeGeneration++;
        _activeDialog.Close();
    }

    private Window PrepareOwner(string title, string message)
    {
        if (string.IsNullOrWhiteSpace(title))
            throw new ArgumentException("Tiêu đề dialog không được rỗng.", nameof(title));
        if (string.IsNullOrWhiteSpace(message))
            throw new ArgumentException("Nội dung dialog không được rỗng.", nameof(message));
        if (_activeDialog is not null)
            throw new InvalidOperationException("Không mở dialog modal chồng lên dialog hiện tại.");

        var owner = _ownerProvider() ?? throw new InvalidOperationException("Chưa có MainWindow để làm Owner cho dialog.");
        EnsureUiThread(owner);
        return owner;
    }

    private bool? ShowModal(Window dialog)
    {
        _activeDialog = dialog;
        try
        {
            return dialog.ShowDialog();
        }
        finally
        {
            _activeDialog = null;
        }
    }

    private static void EnsureUiThread(Window window)
    {
        if (!window.Dispatcher.CheckAccess())
            throw new InvalidOperationException("Dialog phải được gọi trên UI thread của MainWindow.");
    }
}
