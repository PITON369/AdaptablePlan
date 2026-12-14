namespace AdaptablePlan.UI.ViewModels;

// Режим основной вьюхи. Custom — страницы CustomPage (Slot 1..10).
// Pomodoro — сгенерированный день из интервалов работа/перерыв.
public enum ScheduleMode
{
    Day,
    Week,
    Month,
    Year,
    Custom,
    Pomodoro,
}
