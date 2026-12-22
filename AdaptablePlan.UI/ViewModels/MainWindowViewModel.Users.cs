using AdaptablePlan.Core.Models;
using AdaptablePlan.UI.Localization;
using AdaptablePlan.UI.Models;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;

namespace AdaptablePlan.UI.ViewModels;

// Пользователи и учётная запись: список/создание/удаление (для админа),
// выход из учётной записи.
public partial class MainWindowViewModel
{
    private List<User> _allUsers = new();

    public ObservableCollection<User> Users { get; } = new();

    [ObservableProperty]
    private User? _selectedUser;

    [ObservableProperty]
    private bool _confirmDeleteUserAccount;

    [ObservableProperty]
    private bool _confirmDeleteUserData;

    [ObservableProperty]
    private string _newUserLogin = string.Empty;

    [ObservableProperty]
    private string _newUserPassword = string.Empty;

    [ObservableProperty]
    private string _userAdminMessage = string.Empty;

    public bool IsAdmin => _currentUser?.IsAdmin == true;

    public string CurrentUserLogin => _currentUser?.Login ?? string.Empty;

    public bool CanDeleteSelectedUser => SelectedUser != null && SelectedUser.Id != _userId;

    partial void OnSelectedUserChanged(User? value)
    {
        ConfirmDeleteUserAccount = false;
        ConfirmDeleteUserData = false;
        OnPropertyChanged(nameof(CanDeleteSelectedUser));
    }

    private void LoadUsers()
    {
        Users.Clear();
        if (IsAdmin && _db != null)
        {
            try
            {
                _allUsers = _db.Users.GetAllAsync().GetAwaiter().GetResult().ToList();
            }
            catch
            {
                // сервер недоступен - список пользователей пуст
            }
        }
        foreach (var u in _allUsers)
            Users.Add(u);
        if (SelectedUser == null || !Users.Contains(SelectedUser))
            SelectedUser = Users.FirstOrDefault(u => u.Id == _userId) ?? Users.FirstOrDefault();
    }

    [RelayCommand]
    private async Task AddUser()
    {
        UserAdminMessage = string.Empty;
        var login = NewUserLogin.Trim();
        if (login.Length == 0)
        {
            UserAdminMessage = Strings.Get("UserLoginRequired");
            return;
        }
        if (NewUserPassword.Length == 0)
        {
            UserAdminMessage = Strings.Get("UserPasswordRequired");
            return;
        }
        if (_auth == null)
            return;
        try
        {
            await _auth.CreateUserAsync(login, NewUserPassword, false);
        }
        catch
        {
            UserAdminMessage = Strings.Format("UserExists", login);
            return;
        }
        NewUserLogin = string.Empty;
        NewUserPassword = string.Empty;
        LoadUsers();
    }

    [RelayCommand]
    private void RequestDeleteUserAccount()
    {
        ConfirmDeleteUserData = false;
        ConfirmDeleteUserAccount = CanDeleteSelectedUser;
    }

    [RelayCommand]
    private void RequestDeleteUserData()
    {
        ConfirmDeleteUserAccount = false;
        ConfirmDeleteUserData = CanDeleteSelectedUser;
    }

    [RelayCommand]
    private void CancelDeleteUser()
    {
        ConfirmDeleteUserAccount = false;
        ConfirmDeleteUserData = false;
    }

    [RelayCommand]
    private async Task DeleteUserAccount()
    {
        var user = SelectedUser;
        if (user == null || user.Id == _userId || _auth == null)
            return;
        try
        {
            await _auth.DeleteAccountAsync(user.Id);
        }
        catch
        {
            return;
        }
        ConfirmDeleteUserAccount = false;
        LoadUsers();
    }

    [RelayCommand]
    private async Task DeleteUserData()
    {
        var user = SelectedUser;
        if (user == null || _auth == null)
            return;
        try
        {
            await _auth.DeleteUserDataAsync(user.Id);
        }
        catch
        {
            return;
        }
        ConfirmDeleteUserData = false;
    }

    [RelayCommand]
    private void Logout()
    {
        Shutdown();
        _logout?.Invoke();
    }

    private void Shutdown()
    {
        Strings.Changed -= OnStringsChanged;
        StopTaskTimer();
        StopSimpleTimer();
        StopPomodoro();
        SoundPlayer.Stop();
    }
}
