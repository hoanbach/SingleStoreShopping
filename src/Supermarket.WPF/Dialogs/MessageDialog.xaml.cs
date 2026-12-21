using System.Windows;

namespace Supermarket.WPF.Dialogs;

public partial class MessageDialog : Window
{
    public MessageDialog(string title, string message)
    {
        InitializeComponent();
        Title = title;
        MessageText.Text = message;
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();
}
