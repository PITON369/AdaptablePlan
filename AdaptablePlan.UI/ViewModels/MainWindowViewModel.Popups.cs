using AdaptablePlan.UI.Localization;
using AdaptablePlan.UI.Views;
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using System;
using System.Threading.Tasks;
using System.Windows.Input;

namespace AdaptablePlan.UI.ViewModels;

public partial class MainWindowViewModel
{
    // Уведомление по настройке UsePopupWindows: модальное окно перед главным
    // окном либо оверлей в главном окне - содержание и OK одинаковы (OK
    // исполняет ту же команду), звук идёт на месте вызова. Оверлеи выбраны
    // ради телефона, поэтому без десктопного lifetime (Android) всегда
    // показываем оверлей.
    private async Task ShowMessageAsync(Action showOverlay, string? header, string? body, ICommand ok)
    {
        if (!UsePopupWindows
            || Application.Current?.ApplicationLifetime is not IClassicDesktopStyleApplicationLifetime desktop
            || desktop.MainWindow == null)
        {
            showOverlay();
            return;
        }
        var window = new MessageWindow { FontSize = FontSize };
        window.SetMessage(header, body);
        await window.ShowDialog(desktop.MainWindow);
        ok.Execute(null);
    }
}
