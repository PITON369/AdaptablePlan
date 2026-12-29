using AdaptablePlan.Core.Api;
using AdaptablePlan.Core.Data;
using AdaptablePlan.Core.Models;
using AdaptablePlan.Core.Security;
using AdaptablePlan.Core.Settings;
using AdaptablePlan.UI.ViewModels;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Microsoft.Extensions.DependencyInjection;
using System;
using System.Linq;

namespace AdaptablePlan.UI;

public partial class App : Application
{
    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var settings = Models.AppSettings.Load();
            RequestedThemeVariant = settings.ToThemeVariant();
            Localization.Strings.SetLanguage(settings.ToLanguageCode());

            var user = TryAutoLogin(settings);
            if (NeedsUpdate())
                SwitchWindow(new UpdateRequiredWindow { FontSize = settings.FontSize });
            else if (user != null)
                ShowMain(user);
            else
                ShowLogin();
        }

        base.OnFrameworkInitializationCompleted();
    }

    private static bool NeedsUpdate()
    {
#if DEBUG
        return false;
#else
        if (!IsApi)
            return false;
        try
        {
            var min = Api.GetMinVersion();
            return min != null && UpdateService.IsNewer(min, UpdateService.CurrentVersion);
        }
        catch
        {
            // сервер недоступен - работаем как раньше (вход/локальный бэкап)
            return false;
        }
#endif
    }

    private static IServiceProvider Services => ViewModelLocator.Services;

    private static bool IsApi => Services.GetRequiredService<DbType>() == DbType.Api;

    private static IAdaptablePlanDb BaseDb => Services.GetRequiredService<IAdaptablePlanDb>();

    private static ApiClient Api => Services.GetRequiredService<ApiClient>();

    private static IAuthService Auth => Services.GetRequiredService<IAuthService>();

    private static SqliteDbSettings SqliteSettings => Services.GetRequiredService<SqliteDbSettings>();

    private static User? TryAutoLogin(Models.AppSettings settings)
    {
        if (!settings.AutoLogin || settings.LastUserId == Guid.Empty)
            return null;

        if (IsApi)
        {
            if (settings.ApiToken.Length == 0)
                return null;
            Api.Token = settings.ApiToken;
            try
            {
                var user = Api.GetMe();
                if (user == null)
                {
                    Api.Token = string.Empty;
                    return null;
                }
                return user;
            }
            catch
            {
                return FindLocalUser(settings.LastUserId);
            }
        }

        try
        {
            var users = BaseDb.Users.GetAllAsync().GetAwaiter().GetResult();
            var user = users.FirstOrDefault(u => u.Id == settings.LastUserId);
            if (user != null)
                return user;
        }
        catch
        {
            return FindLocalUser(settings.LastUserId);
        }
        return null;
    }

    private static User? FindLocalUser(Guid userId)
    {
        try
        {
            var local = SqliteBackup.LoadUsersFromSqliteAsync(SqliteSettings.DatabasePath).GetAwaiter().GetResult();
            return local.FirstOrDefault(u => u.Id == userId);
        }
        catch
        {
            return null;
        }
    }

    private void OnLoggedIn(User user)
    {
        var settings = Models.AppSettings.Load();
        settings.LastUserId = user.Id;
        if (IsApi)
            settings.ApiToken = Api.Token;
        settings.Save();
        ShowMain(user);
    }

    private void ShowMain(User user)
    {
        IAdaptablePlanDb baseDb;
        if (IsApi)
        {
            var httpDb = new HttpAdaptablePlanDb(Api);
            try
            {
                SqliteBackup.BackupTodayAsync(httpDb, SqliteSettings.DatabasePath).GetAwaiter().GetResult();
            }
            catch
            {
                // сервер недоступен — работаем по старой локальной копии
            }
            baseDb = httpDb;
        }
        else
        {
            baseDb = BaseDb;
        }

        var scoped = new UserScopedAdaptablePlanDb(baseDb, user.Id);
        var vm = new MainWindowViewModel(scoped, Services.GetRequiredService<DbType>(),
            SqliteSettings, user, Auth, ShowLogin, IsApi ? Api : null);
        var settings = Models.AppSettings.Load();
        SwitchWindow(new MainWindow
        {
            DataContext = vm,
            FontSize = settings.FontSize,
        });
    }

    // Экран входа; явный выход также сбрасывает авто-вход, чтобы при
    // следующем старте спросить логин и пароль.
    public void ShowLogin()
    {
        var settings = Models.AppSettings.Load();
        if (settings.LastUserId != Guid.Empty || settings.ApiToken.Length > 0)
        {
            settings.LastUserId = Guid.Empty;
            settings.ApiToken = string.Empty;
            settings.Save();
        }
        if (IsApi)
        {
            Api.Token = string.Empty;
            Api.CurrentUser = null;
        }

        var vm = new LoginViewModel(Auth, DetectRegisterMode(), SqliteSettings.DatabasePath, OnLoggedIn, settings.FontSize);
        SwitchWindow(new LoginWindow
        {
            DataContext = vm,
            FontSize = settings.FontSize,
        });
    }

    private static bool DetectRegisterMode()
    {
        if (IsApi)
        {
            try
            {
                return !Api.HasUsers();
            }
            catch
            {
                // сервер недоступен: показываем обычный вход
                return false;
            }
        }
        try
        {
            return BaseDb.Users.GetAllAsync().GetAwaiter().GetResult().Count == 0;
        }
        catch
        {
            try
            {
                return SqliteBackup.LoadUsersFromSqliteAsync(SqliteSettings.DatabasePath).GetAwaiter().GetResult().Count == 0;
            }
            catch
            {
                return false;
            }
        }
    }

    private static void SwitchWindow(Window window)
    {
        if (Current?.ApplicationLifetime is not IClassicDesktopStyleApplicationLifetime desktop)
            return;
        var old = desktop.MainWindow;
        desktop.MainWindow = window;
        window.Show();
        old?.Close();
    }
}
