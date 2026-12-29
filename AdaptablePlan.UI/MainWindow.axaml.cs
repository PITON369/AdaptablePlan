using System.ComponentModel;
using AdaptablePlan.Core.Api;
using AdaptablePlan.UI.ViewModels;
using AdaptablePlan.UI.Views;
using Avalonia.Controls;

namespace AdaptablePlan.UI;

public partial class MainWindow : Window
{
    private MainWindowViewModel? _vm;

    public MainWindow()
    {
        InitializeComponent();

        // Версия публикации пишется в FileVersion; InformationalVersion в
        // опубликованном exe бывает пустой, поэтому читаем через неё.
        var version = UpdateService.CurrentVersion;
        if (!string.IsNullOrEmpty(version))
            Title = $"AdaptablePlan v{version}";

        DataContextChanged += (_, _) => HookViewModel();
        HookViewModel();
    }

    private void HookViewModel()
    {
        if (_vm is not null)
            _vm.PropertyChanged -= OnVmPropertyChanged;

        _vm = DataContext as MainWindowViewModel;

        if (_vm is not null)
        {
            _vm.PropertyChanged += OnVmPropertyChanged;
            UpdatePage();
        }
    }

    private void OnVmPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(MainWindowViewModel.IsNewTaskOpen)
            or nameof(MainWindowViewModel.IsSettingsOpen))
            UpdatePage();
    }

    // Одна активная вьюха: настройки > главная; форма задачи - панелью справа
    // поверх главной, расписание остаётся видно. План месяца/года показывается
    // прямо в MainView в режимах Month/Year.
    private void UpdatePage()
    {
        if (_vm is null)
            return;

        PageHost.Content = _vm.IsSettingsOpen
            ? (object)new SettingsView()
            : new MainView();

        var editOpen = _vm.IsNewTaskOpen;
        EditPanel.IsVisible = editOpen;
        InputBlocker.IsVisible = editOpen;
        EditHost.Content = editOpen ? new NewTaskEntryView() : null;
    }
}
