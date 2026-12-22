namespace AdaptablePlan.UI.ViewModels;

// Режим основной вьюхи. Custom — страницы CustomPage (Slot 1..10).
// Shared — таблицы других пользователей, которыми с нами поделились.
// Pomodoro — сгенерированный день из интервалов работа/перерыв.
public enum ScheduleMode
{
    Day,
    Week,
    Month,
    Year,
    Custom,
    Shared,
    Pomodoro,
}
