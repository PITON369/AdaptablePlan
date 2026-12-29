using AdaptablePlan.Core.Api;
using AdaptablePlan.UI.Localization;
using AdaptablePlan.UI.ViewModels;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Microsoft.Extensions.DependencyInjection;
using System.Threading.Tasks;

namespace AdaptablePlan.UI;

// Сервер требует версию не ниже минимальной: показываем это окно вместо
// входа в приложение, обновление скачиваем и применяем прямо отсюда.
public partial class UpdateRequiredWindow : Window
{
    private bool _busy;

    public UpdateRequiredWindow()
    {
        InitializeComponent();
    }

    private void OnUpdateClick(object? sender, RoutedEventArgs e)
    {
        if (_busy)
            return;
        _busy = true;
        UpdateButton.IsEnabled = false;
        StatusText.Text = Strings.Get("UpdateDownloading");
        Task.Run(() =>
        {
            var ok = false;
            try
            {
                var api = ViewModelLocator.Services.GetRequiredService<ApiClient>();
                var manifest = UpdateService.FindUpdate(api, UpdateService.CurrentVersion);
                if (manifest != null)
                {
                    UpdateService.DownloadAndStage(api, manifest);
                    ok = true;
                }
            }
            catch
            {
                // сеть/хэш/распаковка - покажем ошибку, повтор по кнопке
            }
            Dispatcher.UIThread.Post(() =>
            {
                if (ok)
                {
                    UpdateService.LaunchUpdateAndExit();
                    if (Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
                        desktop.Shutdown();
                    return;
                }
                _busy = false;
                UpdateButton.IsEnabled = true;
                StatusText.Text = Strings.Get("UpdateFailed");
            });
        });
    }
}
