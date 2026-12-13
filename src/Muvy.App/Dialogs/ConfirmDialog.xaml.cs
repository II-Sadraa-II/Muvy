using System.Windows;

namespace Muvy.App.Dialogs;

public partial class ConfirmDialog : Window
{
    public ConfirmDialog(string title, string message, string yesText = "OK", string noText = "Cancel", bool showCancel = true, bool danger = false)
    {
        InitializeComponent();
        TitleText.Text = title;
        MessageText.Text = message;
        YesButton.Content = yesText;
        NoButton.Content = noText;
        NoButton.Visibility = showCancel ? Visibility.Visible : Visibility.Collapsed;
        if (danger)
        {
            YesButton.Style = (Style)FindResource("DangerButton");
            YesButton.Background = (System.Windows.Media.Brush)FindResource("DangerBrush");
            YesButton.Foreground = System.Windows.Media.Brushes.White;
        }
        Loaded += (_, _) => YesButton.Focus();
    }

    private void Yes_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = true;
        Close();
    }

    private void No_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }
}
