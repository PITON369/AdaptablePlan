using AdaptablePlan.UI.ViewModels;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;

namespace AdaptablePlan.UI.Views;

public partial class PlanView : UserControl
{
    public PlanView()
    {
        InitializeComponent();
    }

    private void OnDigitsTextInput(object? sender, TextInputEventArgs e) => DigitsBox.OnTextInput(sender, e);

    private void OnDigitsTextChanged(object? sender, TextChangedEventArgs e) => DigitsBox.OnTextChanged(sender, e);

    // После потери фокуса показываем фактическое (ограниченное 1..12) значение.
    private void OnRetentionLostFocus(object? sender, RoutedEventArgs e)
    {
        if (sender is TextBox box && DataContext is MainWindowViewModel vm)
            box.Text = vm.PlanRetentionMonths.ToString();
    }
}
