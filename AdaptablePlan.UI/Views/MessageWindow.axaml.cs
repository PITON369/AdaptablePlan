using Avalonia.Controls;
using Avalonia.Interactivity;

namespace AdaptablePlan.UI.Views;

public partial class MessageWindow : Window
{
    public MessageWindow()
    {
        InitializeComponent();
    }

    public void SetMessage(string? header, string? body)
    {
        if (header == null)
            HeaderText.IsVisible = false;
        else
            HeaderText.Text = header;
        if (string.IsNullOrEmpty(body))
            BodyText.IsVisible = false;
        else
            BodyText.Text = body;
        Title = header ?? "AdaptablePlan";
    }

    private void OnOkClick(object? sender, RoutedEventArgs e) => Close();
}
