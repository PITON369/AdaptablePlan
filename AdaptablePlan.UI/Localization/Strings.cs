using Avalonia;
using System;
using System.Collections.Generic;

namespace AdaptablePlan.UI.Localization;

// Единая таблица строк интерфейса: ключ -> (английский, русский).
// Apply() заливает значения в ресурсы приложения, XAML берёт их через
// {DynamicResource ключ}; при смене языка значения обновляются сами.
// Код читает строки через Get(). Язык по умолчанию выбирается по системе.
public static class Strings
{
    private static readonly Dictionary<string, (string En, string Ru)> Table = new()
    {
        // Кнопки и общие надписи
        ["Add"] = ("Add", "Добавить"),
        ["Close"] = ("Close", "Закрыть"),
        ["Save"] = ("Save", "Сохранить"),
        ["Edit"] = ("Edit", "Редактировать"),
        ["Clear"] = ("Clear", "Очистить"),
        ["Cancel"] = ("Cancel", "Отмена"),
        ["Update"] = ("Update", "Обновить"),
        ["Delete"] = ("Delete", "Удалить"),
        ["Remove"] = ("Remove", "Удалить"),
        ["Yes"] = ("Yes", "Да"),
        ["No"] = ("No", "Нет"),
        ["Refresh"] = ("Refresh", "Обновить"),
        ["NewTask"] = ("New task", "Новая задача"),
        ["Settings"] = ("Settings", "Настройки"),
        ["Today"] = ("Today", "Сегодня"),
        ["StartWeekOnMonday"] = ("Start week on Monday", "Неделя начинается с понедельника"),
        ["OK"] = ("OK", "OK"),
        ["Browse"] = ("Browse...", "Обзор..."),
        ["YesDelete"] = ("Yes, delete", "Да, удалить"),
        ["AddTime"] = ("Add time", "Добавить интервал"),
        ["AddAfter"] = ("Add after", "Добавить после"),
        ["MoveUp"] = ("Move up", "Выше"),
        ["MoveDown"] = ("Move down", "Ниже"),
        ["CompactPlan"] = ("Compact plan", "Уплотнить план"),
        ["CompactShift"] = ("Compact shift", "Уплотнить сдвиг"),
        ["AddPlan"] = ("Add plan", "Добавить план"),
        ["AddSphere"] = ("+ Add sphere", "+ Добавить сферу"),
        ["AddDefaultSpheres"] = ("Add default areas", "Добавить стандартные сферы"),
        ["UpdateAvailable"] = ("New version {0} available (yours: {1})", "Доступна новая версия {0} (у вас {1})"),
        ["UpdateDownloading"] = ("Downloading update...", "Загрузка обновления..."),
        ["UpdateReady"] = ("Update downloaded - restart to apply", "Обновление скачано - нужен перезапуск"),
        ["UpdateFailed"] = ("Update failed", "Не удалось обновить"),
        ["UpdateNow"] = ("Update", "Обновить"),
        ["UpdateRestart"] = ("Restart", "Перезапустить"),
        ["UpdateLater"] = ("Later", "Позже"),
        ["UpdateRequired"] = ("Your version is outdated - update to continue",
            "Ваша версия устарела, для использования обновитесь"),
        ["NewItem"] = ("New item", "Новый пункт"),
        ["Start"] = ("Start", "Начало"),
        ["End"] = ("End", "Конец"),
        ["Date"] = ("Date", "Дата"),

        // Колонки дня
        ["Plan"] = ("Plan", "План"),
        ["Shift"] = ("Shift", "Сдвиг"),
        ["Task"] = ("Task", "Задача"),
        ["Time"] = ("Time", "Время"),

        // Режимы и виды страниц
        ["Day"] = ("Day", "День"),
        ["Week"] = ("Week", "Неделя"),
        ["Month"] = ("Month", "Месяц"),
        ["Year"] = ("Year", "Год"),
        ["Custom"] = ("Custom", "Пользовательская"),
        ["Shared"] = ("Shared", "Общие"),
        ["ShareWith"] = ("Share with", "Поделиться с"),
        ["Share"] = ("Share", "Поделиться"),
        ["ShareUserNotFound"] = ("User '{0}' not found.", "Пользователь '{0}' не найден."),
        ["Pomodoro"] = ("Pomodoro", "Помодоро"),
        ["PomodoroN"] = ("Pomodoro {0}", "Помодоро {0}"),
        ["Break"] = ("Break", "Перерыв"),
        ["PomodoroStart"] = ("Start", "Старт"),
        ["Stop"] = ("Stop", "Стоп"),
        ["Skip"] = ("Skip", "Пропустить"),
        ["PomodoroBreakStarted"] = ("Pomodoro {0} done - break", "Помодоро {0} завершён - перерыв"),
        ["PomodoroWorkStarted"] = ("Break over - pomodoro {0}", "Перерыв окончен - помодоро {0}"),
        ["Tasks"] = ("Tasks", "Задачи"),
        ["CustomSlotName"] = ("Custom {0}", "Пользовательская {0}"),
        ["List"] = ("List", "Список"),
        ["Note"] = ("Note", "Заметка"),
        ["MonthPlaceholder"] = ("Month view - placeholder", "Вид месяца - заглушка"),

        // Дни недели (коротко)
        ["Mon"] = ("Mon", "Пн"),
        ["Tue"] = ("Tue", "Вт"),
        ["Wed"] = ("Wed", "Ср"),
        ["Thu"] = ("Thu", "Чт"),
        ["Fri"] = ("Fri", "Пт"),
        ["Sat"] = ("Sat", "Сб"),
        ["Sun"] = ("Sun", "Вс"),

        // Редактор задачи
        ["NewTaskHeader"] = ("New Task", "Новая задача"),
        ["EditTaskHeader"] = ("Edit Task", "Изменить задачу"),
        ["Type"] = ("Type", "Тип"),
        ["Name"] = ("Name", "Название"),
        ["DurationMin"] = ("Duration (min)", "Длительность (мин)"),
        ["DurationPlaceholder"] = ("e.g. 30", "напр. 30"),
        ["Times"] = ("Times", "Интервалы"),
        ["TypeRecurring"] = ("Recurring", "Повторяющаяся"),
        ["TypeFixedTime"] = ("Fixed Time", "Фиксированное время"),
        ["TypeThings"] = ("Things", "Дела"),
        ["TypeOneTime"] = ("One Time (Things)", "Разовая (без времени)"),
        ["DescRecurring"] = ("Repeats on a schedule (days of week, daily, ...). End = start + duration. Time shifts when the day or a task starts late.",
            "Повторяется по расписанию (дни недели, ежедневно, ...). Конец = начало + длительность. Время сдвигается, если день или таска начались позже."),
        ["DescFixedTime"] = ("Fixed start and end times. Never shifts.",
            "Фиксированные начало и конец. Не сдвигается."),
        ["DescThings"] = ("A thing to do on chosen days, with a duration. Shifts like recurring tasks.",
            "Дело на выбранные дни, с длительностью. Сдвигается как повторяющиеся задачи."),
        ["DescOneTime"] = ("One-time task on a specific date, without a time slot.",
            "Разовая задача на конкретную дату, без времени."),
        ["ValName"] = ("Enter a task name.", "Введите название задачи."),
        ["ValDuration"] = ("Duration must be a positive whole number of minutes (e.g. 30).",
            "Длительность - положительное целое число минут (например, 30)."),
        ["ValAddTime"] = ("Add at least one time (days + start).",
            "Добавьте хотя бы одно время (дни + начало)."),
        ["ValStartMissing"] = ("Select a start time for every time slot.",
            "Выберите время начала для каждого набора."),
        ["ValEndMissing"] = ("Select an end time for every time slot.",
            "Выберите время окончания для каждого набора."),
        ["ValEndAfterStart"] = ("End time must be later than start time.",
            "Время окончания должно быть позже начала."),
        ["ValDayMissing"] = ("Select at least one day for every time slot.",
            "Выберите хотя бы один день для каждого набора."),
        ["ValDateMissing"] = ("Select a date for the task.", "Выберите дату задачи."),
        ["OverlapOn"] = ("Time overlaps with '{0}' on {1}", "Время пересекается с '{0}' ({1})"),
        ["ShiftChainAsk"] = ("Move these tasks?", "Подвинуть эти задачи?"),
        ["SwapFixedConfirm"] = ("Swap with a fixed-time task?", "Поменять местами с фиксированной таской?"),
        ["ConflictsWith"] = ("Conflicts with schedule: ", "Пересекается с расписанием: "),
        ["FinishTask"] = ("Finish Task", "Завершить задачу"),
        ["StartTask"] = ("Start Task", "Запустить задачу"),
        ["StartFirstTask"] = ("Start First Task", "Запустить первую задачу"),
        ["TimeLeft"] = ("Time left: ", "Осталось: "),
        ["MinShort"] = ("min", "мин"),
        ["TimerFromList"] = ("From list", "Из списка"),
        ["TimerManual"] = ("Manual", "Вручную"),
        ["TimerStart"] = ("Start timer", "Запустить таймер"),
        ["TimerDone"] = ("Timer finished!", "Таймер завершён!"),

        // Настройки
        ["SettingsHeader"] = ("Settings", "Настройки"),
        ["ScheduleSection"] = ("Schedule", "Расписание"),
        ["AutoStartNext"] = ("Auto-start next task after finishing one",
            "Запускать следующую задачу после завершения"),
        ["HideUnshifted"] = ("Hide unshifted time columns in Day view",
            "Скрывать столбцы несдвинутого времени в режиме День"),
        ["WrapFixedTasks"] = ("Shifted tasks wrap around fixed ones (otherwise they are cut)",
            "Сдвинутые таски обтекают фиксированные (иначе обрезаются)"),
        ["OrderByShifted"] = ("Day list ordered by shifted time (otherwise by plan)",
            "Строить список дня по сдвинутому времени (иначе по плану)"),
        ["PopupWindows"] = ("Show messages in separate windows", "Показывать сообщения отдельными окнами"),
        ["DayStartsAt"] = ("Day starts at", "День начинается в"),
        ["TimeupSound"] = ("Time-up sound", "Звук окончания задачи"),
        ["Appearance"] = ("Appearance", "Внешний вид"),
        ["FontSize"] = ("Font size", "Размер шрифта"),
        ["Theme"] = ("Theme", "Тема"),
        ["Language"] = ("Language", "Язык"),
        ["ThemeSystem"] = ("System", "Системная"),
        ["ThemeLight"] = ("Light", "Светлая"),
        ["ThemeDark"] = ("Dark", "Тёмная"),
        ["LangSystem"] = ("System", "Системный"),
        ["LangEnglish"] = ("English", "Английский"),
        ["LangRussian"] = ("Russian", "Русский"),
        ["Database"] = ("Database", "База данных"),
        ["DeleteDatabase"] = ("Delete database", "Удалить базу данных"),
        ["DeletePastOneTime"] = ("Delete past one-time tasks", "Удалить прошедшие разовые таски"),
        ["DeleteOldOneTime"] = ("Delete these one-time tasks?", "Удалить эти разовые таски?"),
        ["DeleteTaskConfirm"] = ("Delete this task?", "Удалить эту таску?"),
        ["NoOneTimeTasks"] = ("No one-time tasks to delete", "Разовые таски отсутствуют"),
        ["CollapseFixed"] = ("{0}: shifted into {2}'s time ({3}-{4}) - starts and ends at {1}; planned {5}-{6}",
            "{0}: сдвинулась на время {2} ({3}-{4}) - началась и закончилась в {1}; по плану {5}-{6}"),
        ["CollapseShift"] = ("{0}: the day's shifts made it start and end at {1}; planned {2}-{3}",
            "{0}: из-за сдвигов дня началась и закончилась в {1}; по плану {2}-{3}"),
        ["CompactBlocked"] = ("There is a gap, movement blocked by fixed task \"{0}\" plan {1}-{2} shift {3}-{4}",
            "Есть промежуток, движение заблокировано фиксированной таской \"{0}\" план {1}-{2} сдвиг {3}-{4}"),
        ["FixedTask"] = ("a fixed task", "фиксированная таска"),
        ["FixedCollision"] = ("It's time for {0}, but {1} is still running", "Время {0} подошло, а {1} ещё идёт"),
        ["DeleteConfirm"] = ("Delete all data? This cannot be undone.",
            "Удалить все данные? Это действие нельзя отменить."),
        ["AccountSection"] = ("Account", "Учётная запись"),
        ["Logout"] = ("Log out", "Выйти"),
        ["UsersSection"] = ("Users", "Пользователи"),
        ["LoginField"] = ("Login", "Логин"),
        ["PasswordField"] = ("Password", "Пароль"),
        ["AddUser"] = ("Add user", "Добавить пользователя"),
        ["UserLoginRequired"] = ("Enter a login.", "Введите логин."),
        ["UserPasswordRequired"] = ("Enter a password.", "Введите пароль."),
        ["UserExists"] = ("User '{0}' already exists or could not be created.",
            "Пользователь '{0}' уже существует или не может быть создан."),
        ["DeleteUserAccount"] = ("Delete user account", "Удалить учётку пользователя"),
        ["DeleteUserData"] = ("Delete user database", "Удалить БД пользователя"),
        ["DeleteUserAccountConfirm"] = ("Delete this user's account?", "Удалить учётку этого пользователя?"),
        ["DeleteUserDataConfirm"] = ("Delete all data of this user?", "Удалить все данные этого пользователя?"),

        // Экран входа
        ["LoginTitle"] = ("Sign in", "Вход"),
        ["RegisterTitle"] = ("Create administrator", "Создать администратора"),
        ["LoginLabel"] = ("Login", "Логин"),
        ["PasswordLabel"] = ("Password", "Пароль"),
        ["SignIn"] = ("Sign in", "Войти"),
        ["CreateAdmin"] = ("Create", "Создать"),
        ["LoginEmpty"] = ("Enter login and password.", "Введите логин и пароль."),
        ["LoginError"] = ("Wrong login or password.", "Неверный логин или пароль."),
        ["LoginUnavailable"] = ("Cannot create user: database unavailable.",
            "Не удалось создать пользователя: база недоступна."),

        // Статусы и баннеры БД
        ["StatusLoading"] = ("Loading...", "Загрузка..."),
        ["StatusLocalDb"] = ("Data loaded from local database", "Данные загружены из локальной базы"),
        ["StatusServerDb"] = ("Data loaded from server database", "Данные загружены с сервера"),
        ["StatusBackup"] = ("Data loaded from local backup (server unavailable)",
            "Данные загружены из локальной копии (сервер недоступен)"),
        ["StatusRefreshed"] = ("Refreshed from database", "Обновлено из базы"),
        ["StatusDefaultNoDb"] = ("Default data - no database", "Данные по умолчанию - нет базы"),
        ["StatusDefaultNoDbAvailable"] = ("Default data - no database available",
            "Данные по умолчанию - база недоступна"),
        ["StatusCleared"] = ("Database cleared - defaults restored",
            "База очищена - восстановлены данные по умолчанию"),
        ["BannerBackup"] = ("Database server unreachable - using local backup copy{0}. Changes are NOT saved!",
            "Сервер базы данных недоступен - работаем по локальной копии{0}. Изменения НЕ сохраняются!"),
        ["BannerNoDb"] = ("No database available - showing default data. Changes are NOT saved!",
            "База данных недоступна - показаны данные по умолчанию. Изменения НЕ сохраняются!"),

        // Экран планов
        ["PlanMonth"] = ("Month plan", "План месяца"),
        ["PlanYear"] = ("Year plan", "План года"),
        ["WeekN"] = ("Week {0}", "Неделя {0}"),
        ["WantToLearn"] = ("Want to learn", "Хочу научиться"),
        ["WantToImprove"] = ("Want to improve", "Хочу улучшить"),
        ["WantToTry"] = ("Want to try", "Хочу попробовать"),
        ["WantToAchieve"] = ("Want to achieve", "Хочу достичь"),
        ["Spheres"] = ("Areas I want to improve", "Сферы, которые хочу прокачать"),
        ["Articles"] = ("Articles and books", "Статьи и литература"),
        ["Courses"] = ("Courses and webinars", "Курсы и вебинары"),
        ["Events"] = ("Events", "Мероприятия"),
        ["PlansForMonth"] = ("Plans for the month", "Планы на месяц"),
        ["PlansForYear"] = ("Plans for the year", "Планы на год"),
        ["PlanMonthName"] = ("Month plan - {0}", "План месяца {0}"),
        ["PlanYearName"] = ("Year plan - {0}", "План года {0}"),
        ["PlanRetentionLabel"] = ("Delete old plans after", "Удалять старые планы через"),
        ["MonthsShortUnit"] = ("months", "мес."),
        ["CleanupOldPlans"] = ("Clean old plans", "Очистить старые планы"),

        // Оверлей времени
        ["TimeIsUp"] = ("Time is up!", "Время вышло!"),
        ["TimeUpNext"] = ("Next: {0}", "Дальше: {0}"),
        ["TimeUpNextFixed"] = ("Next: {0} at {1} (fixed time)", "Дальше: {0} в {1} (фиксированное время)"),

        // Дефолтные сферы плана
        ["SphereProfession"] = ("Profession", "Профессия"),
        ["SphereHealth"] = ("Health", "Здоровье"),
        ["SphereSport"] = ("Sport", "Спорт"),
        ["SphereFamily"] = ("Family", "Семья"),
        ["SphereEducation"] = ("Self-education", "Самообразование"),
        ["SphereLanguage"] = ("Language", "Язык"),
        ["SphereOther"] = ("Other", "Прочее"),
    };

    public static string Language { get; private set; } = "en";

    public static event Action? Changed;

    public static void SetLanguage(string code)
    {
        Language = code == "ru" ? "ru" : "en";
        Apply();
        Changed?.Invoke();
    }

    public static string Get(string key)
        => Table.TryGetValue(key, out var v) ? (Language == "ru" ? v.Ru : v.En) : key;

    public static string Format(string key, params object[] args)
        => string.Format(Get(key), args);

    public static void Apply()
    {
        var res = Application.Current?.Resources;
        if (res == null)
            return;
        foreach (var (key, value) in Table)
            res[key] = Language == "ru" ? value.Ru : value.En;
    }
}
