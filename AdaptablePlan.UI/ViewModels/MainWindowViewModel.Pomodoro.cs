using AdaptablePlan.UI.Localization;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using System;

namespace AdaptablePlan.UI.ViewModels;

// Помидорный таймер: циклы работа/перерыв выбранного типа ("25-5", "50-10", ...).
// Фазы сменяются автоматически, каждая смена - звук и сообщение, как у
// простого таймера. "Пропустить" переводит фазу досрочно, без звука.
public partial class MainWindowViewModel
{
    private enum PomodoroPhase { None, Work, Break }

    private DispatcherTimer? _pomodoroTimer;
    private DateTime _pomodoroTarget;
    private PomodoroPhase _pomodoroPhase = PomodoroPhase.None;
    private int _pomodorosDone;

    [ObservableProperty]
    private bool _isPomodoroRunning;

    [ObservableProperty]
    private string _pomodoroPhaseText = string.Empty;

    [ObservableProperty]
    private string _pomodoroTimeLeftText = string.Empty;

    [ObservableProperty]
    private bool _isPomodoroNoticeOpen;

    [ObservableProperty]
    private string _pomodoroNoticeText = string.Empty;

    [RelayCommand]
    private void StartPomodoro()
    {
        StopPomodoro();
        if (!TryParsePomodoroType(out var work, out var rest))
            return;
        _pomodorosDone = 0;
        StartPomodoroPhase(PomodoroPhase.Work, work);
    }

    [RelayCommand]
    private void StopPomodoro()
    {
        _pomodoroTimer?.Stop();
        _pomodoroTimer = null;
        IsPomodoroRunning = false;
        _pomodoroPhase = PomodoroPhase.None;
        PomodoroPhaseText = string.Empty;
        PomodoroTimeLeftText = string.Empty;
        SoundPlayer.Stop();
        IsPomodoroNoticeOpen = false;
    }

    [RelayCommand]
    private void OkPomodoroNotice()
    {
        IsPomodoroNoticeOpen = false;
        SoundPlayer.Stop();
    }

    // Досрочный переход: работа -> перерыв, перерыв -> следующая помидорка.
    [RelayCommand]
    private void SkipPomodoroPhase()
    {
        if (!IsPomodoroRunning || !TryParsePomodoroType(out var work, out var rest))
            return;
        if (_pomodoroPhase == PomodoroPhase.Work)
        {
            _pomodorosDone++;
            StartPomodoroPhase(PomodoroPhase.Break, rest);
        }
        else if (_pomodoroPhase == PomodoroPhase.Break)
            StartPomodoroPhase(PomodoroPhase.Work, work);
    }

    private bool TryParsePomodoroType(out int work, out int rest)
    {
        work = rest = 0;
        var parts = PomodoroType.Split('-');
        return parts.Length == 2
            && int.TryParse(parts[0], out work) && int.TryParse(parts[1], out rest)
            && work > 0 && rest > 0;
    }

    private void StartPomodoroPhase(PomodoroPhase phase, int minutes)
    {
        _pomodoroTimer?.Stop();
        _pomodoroPhase = phase;
        PomodoroPhaseText = phase == PomodoroPhase.Work
            ? Strings.Format("PomodoroN", _pomodorosDone + 1)
            : Strings.Get("Break");
        IsPomodoroRunning = true;
        _pomodoroTarget = DateTime.Now.AddMinutes(minutes);
        _pomodoroTimer = new DispatcherTimer(TimeSpan.FromSeconds(1), DispatcherPriority.Background,
            (_, _) => OnPomodoroTick());
        UpdatePomodoroTimeLeft();
        _pomodoroTimer.Start();
    }

    private void UpdatePomodoroTimeLeft()
    {
        var left = _pomodoroTarget - DateTime.Now;
        PomodoroTimeLeftText = left > TimeSpan.Zero
            ? (left >= TimeSpan.FromHours(1)
                ? left.ToString(@"h\:mm\:ss")
                : left.ToString(@"mm\:ss"))
            : "00:00";
    }

    private void OnPomodoroTick()
    {
        if (_pomodoroTarget - DateTime.Now > TimeSpan.Zero)
        {
            UpdatePomodoroTimeLeft();
            return;
        }
        if (!TryParsePomodoroType(out var work, out var rest))
        {
            StopPomodoro();
            return;
        }
        if (_pomodoroPhase == PomodoroPhase.Work)
        {
            _pomodorosDone++;
            PomodoroNoticeText = Strings.Format("PomodoroBreakStarted", _pomodorosDone);
            SoundPlayer.Play(SoundFile);
            _ = ShowMessageAsync(() => IsPomodoroNoticeOpen = true, null, PomodoroNoticeText,
                OkPomodoroNoticeCommand);
            StartPomodoroPhase(PomodoroPhase.Break, rest);
        }
        else
        {
            PomodoroNoticeText = Strings.Format("PomodoroWorkStarted", work);
            SoundPlayer.Play(SoundFile);
            _ = ShowMessageAsync(() => IsPomodoroNoticeOpen = true, null, PomodoroNoticeText,
                OkPomodoroNoticeCommand);
            StartPomodoroPhase(PomodoroPhase.Work, work);
        }
    }
}
