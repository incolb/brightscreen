using System.Windows;
using System.Windows.Input;
using BrightScreen.Core.Services;

namespace BrightScreen.Views;

public partial class SavePresetDialog : Window
{
    public string PresetName { get; private set; } = string.Empty;

    public SavePresetDialog()
    {
        InitializeComponent();
        var loc = LocalizationService.Current;
        TitleText.Text = loc["SavePresetTitle"];
        PromptText.Text = loc["SavePresetPrompt"];
        SaveBtn.Content = loc["Save"];
        CancelBtn.Content = loc["Cancel"];

        Loaded += (_, _) =>
        {
            NameInput.Focus();
            NameInput.SelectAll();
        };
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        string text = NameInput.Text.Trim();
        if (string.IsNullOrWhiteSpace(text)) return;
        PresetName = text;
        DialogResult = true;
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
    }

    private void Window_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            Save_Click(sender, e);
            e.Handled = true;
        }
        else if (e.Key == Key.Escape)
        {
            DialogResult = false;
            e.Handled = true;
        }
    }
}
