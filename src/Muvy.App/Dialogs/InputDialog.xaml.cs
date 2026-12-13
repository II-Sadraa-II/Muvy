using System.Windows;

namespace Muvy.App.Dialogs;

public partial class InputDialog : Window
{
    public InputDialog(string title, string message, string initial = "", string placeholder = "", bool multiline = false, string okText = "Save")
    {
        InitializeComponent();
        TitleText.Text = title;
        MessageText.Text = message;
        InputBox.Text = initial;
        InputBox.Tag = placeholder;
        if (multiline)
        {
            InputBox.AcceptsReturn = true;
            InputBox.TextWrapping = TextWrapping.Wrap;
            InputBox.Height = 180;
            InputBox.VerticalContentAlignment = VerticalAlignment.Top;
        }
        Loaded += (_, _) =>
        {
            InputBox.Focus();
            InputBox.CaretIndex = InputBox.Text.Length;
        };
        OkButton.Content = okText;
    }

    public string Value => InputBox.Text.Trim();

    private void Ok_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = true;
        Close();
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }
}
