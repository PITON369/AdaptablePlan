using AdaptablePlan.Core.Data;
using AdaptablePlan.Core.Models;
using AdaptablePlan.Core.Security;
using AdaptablePlan.UI.Localization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace AdaptablePlan.UI.ViewModels;

// Экран входа/первого запуска. Пока пользователей нет - создание первого
// (он же администратор). Сервер недоступен - вход проверяется по локальной
// копии пользователей из SQLite-бэкапа.
public partial class LoginViewModel : ObservableObject
{
    private readonly IAuthService? _auth;
    private readonly string _sqlitePath;
    private readonly Action<User> _onSuccess;

    [ObservableProperty]
    private string _login = string.Empty;

    [ObservableProperty]
    private string _password = string.Empty;

    [ObservableProperty]
    private string _errorMessage = string.Empty;

    [ObservableProperty]
    private double _fontSize = 12;

    [ObservableProperty]
    private bool _isRegisterMode;

    public bool HasError => ErrorMessage.Length > 0;

    public string HeaderText => IsRegisterMode ? Strings.Get("RegisterTitle") : Strings.Get("LoginTitle");

    public string SubmitText => IsRegisterMode ? Strings.Get("CreateAdmin") : Strings.Get("SignIn");

    partial void OnErrorMessageChanged(string value) => OnPropertyChanged(nameof(HasError));

    partial void OnIsRegisterModeChanged(bool value)
    {
        OnPropertyChanged(nameof(HeaderText));
        OnPropertyChanged(nameof(SubmitText));
    }

    public LoginViewModel(IAuthService? auth, bool isRegisterMode, string sqlitePath, Action<User> onSuccess, double fontSize)
    {
        _auth = auth;
        _sqlitePath = sqlitePath;
        _onSuccess = onSuccess;
        FontSize = fontSize;
        IsRegisterMode = isRegisterMode;
    }

    private List<User> LoadLocalUsers()
    {
        try
        {
            return SqliteBackup.LoadUsersFromSqliteAsync(_sqlitePath).GetAwaiter().GetResult();
        }
        catch
        {
            return new List<User>();
        }
    }

    [RelayCommand]
    private async Task Submit()
    {
        ErrorMessage = string.Empty;
        var login = Login.Trim();
        if (login.Length == 0 || Password.Length == 0)
        {
            ErrorMessage = Strings.Get("LoginEmpty");
            return;
        }
        if (_auth == null)
        {
            ErrorMessage = Strings.Get("LoginUnavailable");
            return;
        }

        if (IsRegisterMode)
        {
            try
            {
                var user = await _auth.CreateUserAsync(login, Password, false);
                _onSuccess(user);
            }
            catch
            {
                ErrorMessage = Strings.Get("LoginUnavailable");
            }
            return;
        }

        var serverDown = false;
        User? found;
        try
        {
            found = await _auth.AuthenticateAsync(login, Password);
        }
        catch
        {
            serverDown = true;
            found = LoadLocalUsers().FirstOrDefault(u => string.Equals(u.Login, login, StringComparison.OrdinalIgnoreCase));
            if (found != null && !PasswordHasher.Verify(Password, found.PasswordHash))
                found = null;
        }

        if (found == null)
        {
            ErrorMessage = Strings.Get(serverDown ? "LoginUnavailable" : "LoginError");
            return;
        }
        _onSuccess(found);
    }
}
