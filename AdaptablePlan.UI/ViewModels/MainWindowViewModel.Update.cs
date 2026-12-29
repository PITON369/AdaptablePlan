using AdaptablePlan.Core.Api;
using AdaptablePlan.UI.Localization;
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using System;
using System.Threading.Tasks;

namespace AdaptablePlan.UI.ViewModels;

// Проверка и установка обновления через AdaptablePlan.Server (только в
// режиме Api): при старте в фоне спрашиваем версию, показываем баннер;
// по кнопке скачиваем, по второй - перезапускаем через update.cmd.
public partial class MainWindowViewModel
{
    private ApiClient? _api;
    private UpdateManifest? _updateManifest;
    private bool _updateDownloaded;
    private bool _updateFailed;
    private bool _updateBusy;
    private string _updateCurrentVersion = string.Empty;

    [ObservableProperty]
    private bool _isUpdateAvailable;

    [ObservableProperty]
    private string _updateBannerText = string.Empty;

    [ObservableProperty]
    private string _updateActionText = string.Empty;

    [ObservableProperty]
    private bool _canRollback;

    private void InitUpdates(ApiClient? api)
    {
        _api = api;
#if !DEBUG
        CanRollback = UpdateService.HasPreviousVersion;
        if (api == null)
            return;
        _updateCurrentVersion = UpdateService.CurrentVersion;
        Task.Run(CheckUpdate);
#endif
    }

    [RelayCommand]
    private void Rollback()
    {
        if (!UpdateService.HasPreviousVersion)
            return;
        UpdateService.LaunchRollbackAndExit();
        if (Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
            desktop.Shutdown();
    }

    private void CheckUpdate()
    {
        try
        {
            var manifest = UpdateService.FindUpdate(_api!, _updateCurrentVersion);
            if (manifest == null)
                return;
            Dispatcher.UIThread.Post(() =>
            {
                _updateManifest = manifest;
                RefreshUpdateTexts();
                IsUpdateAvailable = true;
            });
        }
        catch
        {
            // сервер недоступен или манифеста нет - обновление просто не предлагаем
        }
    }

    private void RefreshUpdateTexts()
    {
        if (_updateManifest == null)
            return;
        if (_updateBusy)
        {
            UpdateBannerText = Strings.Get("UpdateDownloading");
            UpdateActionText = Strings.Get("UpdateNow");
        }
        else if (_updateFailed)
        {
            UpdateBannerText = Strings.Get("UpdateFailed");
            UpdateActionText = Strings.Get("UpdateNow");
        }
        else if (_updateDownloaded)
        {
            UpdateBannerText = Strings.Get("UpdateReady");
            UpdateActionText = Strings.Get("UpdateRestart");
        }
        else
        {
            UpdateBannerText = Strings.Format("UpdateAvailable", _updateManifest.Version, _updateCurrentVersion);
            UpdateActionText = Strings.Get("UpdateNow");
        }
    }

    [RelayCommand]
    private void UpdateNow()
    {
        if (_updateManifest == null || _api == null || _updateBusy)
            return;
        if (_updateDownloaded)
        {
            UpdateService.LaunchUpdateAndExit();
            if (Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
                desktop.Shutdown();
            return;
        }
        _updateBusy = true;
        _updateFailed = false;
        RefreshUpdateTexts();
        var manifest = _updateManifest;
        Task.Run(() =>
        {
            var ok = false;
            try
            {
                UpdateService.DownloadAndStage(_api, manifest);
                ok = true;
            }
            catch
            {
                // сеть/хэш/распаковка - баннер покажет ошибку, повтор по кнопке
            }
            Dispatcher.UIThread.Post(() =>
            {
                _updateBusy = false;
                _updateDownloaded = ok;
                _updateFailed = !ok;
                RefreshUpdateTexts();
            });
        });
    }

    [RelayCommand]
    private void DismissUpdate() => IsUpdateAvailable = false;
}
