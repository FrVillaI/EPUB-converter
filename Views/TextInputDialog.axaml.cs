using Avalonia.Controls;
using Avalonia.Interactivity;

namespace EpubConverter.Views;

public partial class TextInputDialog : Window
{
    public TextInputDialog(string prompt, string initial = "")
    {
        InitializeComponent();
        LblPrompt.Text = prompt;
        TbInput.Text = initial;
        TbInput.SelectAll();
    }

    private void OnAccept(object? sender, RoutedEventArgs e) =>
        Close(TbInput.Text);

    private void OnCancel(object? sender, RoutedEventArgs e) =>
        Close(null);
}
