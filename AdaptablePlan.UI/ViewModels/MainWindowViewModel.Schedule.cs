using AdaptablePlan.Core.Data;
using AdaptablePlan.Core.Models;
using AdaptablePlan.UI.Localization;
using AdaptablePlan.UI.Models;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using Avalonia.Media;

namespace AdaptablePlan.UI.ViewModels;

// Расписание: выбранный режим/дата, разворот шаблонов в даты (ScheduleExpander),
// вьюхи Day/Week и недельная сетка на реальных датах.
public partial class MainWindowViewModel
{
    [ObservableProperty]
    private ScheduleMode _mode = ScheduleMode.Day;

    [ObservableProperty]
    private DateTime _selectedDate = DateTime.Today;

    // Радио-кнопки режимов: двухсторонний биндинг на bool-свойства.
    public bool IsDayMode
    {
        get => Mode == ScheduleMode.Day;
        set { if (value) Mode = ScheduleMode.Day; }
    }

    public bool IsWeekMode
    {
        get => Mode == ScheduleMode.Week;
        set { if (value) Mode = ScheduleMode.Week; }
    }

    public bool IsMonthMode
    {
        get => Mode == ScheduleMode.Month;
        set { if (value) Mode = ScheduleMode.Month; }
    }

    public bool IsYearMode
    {
        get => Mode == ScheduleMode.Year;
        set { if (value) Mode = ScheduleMode.Year; }
    }

    public bool IsCustomMode
    {
        get => Mode == ScheduleMode.Custom;
        set { if (value) Mode = ScheduleMode.Custom; }
    }

    public bool IsPomodoroMode
    {
        get => Mode == ScheduleMode.Pomodoro;
        set { if (value) Mode = ScheduleMode.Pomodoro; }
    }

    // Типы помидорки "работа-перерыв" в минутах; выбранный хранится в настройках.
    public string[] PomodoroTypes { get; } = ["25-5", "50-10", "20-20", "30-30", "40-40", "50-50", "60-60"];

    [ObservableProperty]
    private string _pomodoroType = "25-5";

    partial void OnPomodoroTypeChanged(string value)
    {
        SaveAppearance();
        RegenerateSchedule();
    }

    // Кнопка Start/Finish Task нужна только там, где есть список задач дня:
    // режим Day и Custom-страница вида «день».
    public bool ShowTaskButton
        => Mode == ScheduleMode.Day
           || (Mode == ScheduleMode.Custom && SelectedCustomPage?.IsDayView == true);

    // Edit/Delete работают только с настоящими пунктами расписания;
    // обёртки записей Custom-страниц и пункты помидорки не редактируются.
    public bool CanEditTask
        => SelectedItem != null && SelectedItem.CustomSource == null && !SelectedItem.IsPomodoro;

    public string SelectedDateText
        => Mode is ScheduleMode.Day or ScheduleMode.Week or ScheduleMode.Month or ScheduleMode.Pomodoro
            ? SelectedDate.ToString("ddd d MMM yyyy", new CultureInfo(Strings.Language))
            : string.Empty;

    partial void OnModeChanged(ScheduleMode value)
    {
        OnPropertyChanged(nameof(IsDayMode));
        OnPropertyChanged(nameof(IsWeekMode));
        OnPropertyChanged(nameof(IsMonthMode));
        OnPropertyChanged(nameof(IsYearMode));
        OnPropertyChanged(nameof(IsCustomMode));
        OnPropertyChanged(nameof(IsPomodoroMode));
        OnPropertyChanged(nameof(ShowTaskButton));
        OnPropertyChanged(nameof(IsDayModeAndListMode));
        OnPropertyChanged(nameof(IsDayModeAndManualMode));
        OnPropertyChanged(nameof(SelectedDateText));
        OnPropertyChanged(nameof(ChecklistEntries));
        OnPropertyChanged(nameof(ChecklistTitle));
        OnPropertyChanged(nameof(CurrentPlanTitle));
        OnPropertyChanged(nameof(PlanWeeks));
        RebuildMonthPlanGrid();
        RegenerateSchedule();
    }

    partial void OnSelectedDateChanged(DateTime value)
    {
        OnPropertyChanged(nameof(SelectedDateText));
        OnPropertyChanged(nameof(CurrentPlanTitle));
        RebuildMonthPlanGrid();
        RegenerateSchedule();
        OnPropertyChanged(nameof(CustomConflictText));
    }

    partial void OnStartWeekOnMondayChanged(bool value)
    {
        RegenerateSchedule();
        SaveAppearance();
    }

    private ScheduleItem? _lastSelectedItem;

    // Порядок колонок сетки (индекс ячейки для каждой даты) — нужен для
    // обновления столбца Time при выборе таски.
    private Dictionary<DateTime, int>? _dayCellIndex;

    // Положения задач в колонках дня для отрисовки rowspan (индекс по
    // WeekDayHeaders); строятся в конце BuildWeekGrid.
    public IReadOnlyList<WeekTaskPlacement>[] WeekDayPlacements { get; private set; } = Array.Empty<IReadOnlyList<WeekTaskPlacement>>();

    partial void OnSelectedItemChanged(ScheduleItem? value)
    {
        if (!ReferenceEquals(_lastSelectedItem, value))
        {
            if (_lastSelectedItem != null)
                _lastSelectedItem.IsSelected = false;
            _lastSelectedItem = value;
            if (value != null)
                value.IsSelected = true;
        }
        SelectedTask = value?.Template;
        SelectedTimeText = value == null || string.IsNullOrEmpty(value.StartTime)
            ? string.Empty
            : $"{ShortDayName(value.Day)} {value.StartTime}-{value.EndTime}";
        HasSelectedTime = SelectedTimeText.Length > 0;
        UpdateTimeLabels();
        OnPropertyChanged(nameof(CanToggleTask));
        OnPropertyChanged(nameof(CanEditTask));
        OnPropertyChanged(nameof(TaskActionText));
    }

    private static TimeSpan? ParseTime(string? t)
        => ScheduleExpander.TryParseTime(t, out var ts) ? ts : null;

    // Фиксированные интервалы план-дня: окно в 2 календарных дня, чтобы
    // утро следующего дня до границы дня попало в свой план-день.
    private List<(TimeSpan Start, TimeSpan End)> FixedIntervalsForPlanDay(DateTime planDay)
    {
        var result = new List<(TimeSpan, TimeSpan)>();
        var dayStart = DayStart ?? new TimeSpan(7, 0, 0);
        foreach (var t in TaskTemplates.Concat(OneTimeTasks).Where(x => x.Type == TaskType.FixedTime))
            foreach (var (date, start, end) in ScheduleExpander.Expand(t, planDay, 2))
            {
                if (!ScheduleExpander.TryParseTime(start, out var fs) || !ScheduleExpander.TryParseTime(end, out var fe))
                    continue;
                if (fe <= fs)
                    fe = fe.Add(TimeSpan.FromHours(24));
                if ((fs < dayStart ? date.AddDays(-1) : date) == planDay)
                    result.Add((fs, fe));
            }
        return result;
    }

    // Ключ порядка план-дня: базовый старт или, по настройке
    // OrderByShiftedTime, сдвинутый (отображаемый); ночные пункты (до границы
    // дня) идут в конец дня (+24ч), таски без времени - самими последними.
    private TimeSpan DayOrderKey(ScheduleItem i)
        => DayOrderTimeKey(OrderByShiftedTime ? i.StartTime : i.BaseStartTime, i);

    // Вторичный ключ при равных стартах (например, нулевой след на старте
    // фиксированной): по концу интервала - короткий встаёт перед длинным.
    private TimeSpan DayOrderEndKey(ScheduleItem i)
        => DayOrderTimeKey(i.EndTime, i);

    private TimeSpan DayOrderTimeKey(string? text, ScheduleItem i)
    {
        if (i.SortKeyOverride is TimeSpan k)
            return k;
        var t = ParseTime(text);
        if (t == null)
            return TimeSpan.MaxValue;
        var dayStart = DayStart ?? new TimeSpan(7, 0, 0);
        return t.Value < dayStart ? t.Value.Add(TimeSpan.FromHours(24)) : t.Value;
    }

    // Окно видимости для текущего режима: начало и число дней. День и неделя
    // берут на один календарный день больше: его раннее утро (до границы дня)
    // принадлежит предыдущему план-дню и попадает в его список/колонку.
    private (DateTime Start, int Days) VisibilityWindow()
    {
        var d = SelectedDate.Date;
        return Mode switch
        {
            ScheduleMode.Day => (d, 2),
            ScheduleMode.Week => (WeekStart(d), 8),
            ScheduleMode.Month => (new DateTime(d.Year, d.Month, 1), DateTime.DaysInMonth(d.Year, d.Month)),
            ScheduleMode.Year => (new DateTime(d.Year, 1, 1), DateTime.IsLeapYear(d.Year) ? 366 : 365),
            _ => (WeekStart(d), 7),
        };
    }

    // Первый день недели-колонки по настройке StartWeekOnMonday.
    private DateTime WeekStart(DateTime d)
        => StartWeekOnMonday
            ? d.AddDays(-((int)d.DayOfWeek + 6) % 7)
            : d.AddDays(-(int)d.DayOfWeek);

    private void RegenerateSchedule()
    {
        // Отчёт Custom-страницы: те же шаблоны вьюх (DayView/WeekView), но
        // данные — записи страницы, а не расписание шаблонов задач.
        if (Mode == ScheduleMode.Custom && !IsCustomEditor)
        {
            Schedule.Clear();
            WeekDayHeaders.Clear();
            WeekRows.Clear();
            BuildCustomDisplay();
            return;
        }

        // Month сейчас — заглушка, Year — чек-лист: пункты расписания им не нужны.
        if (Mode is ScheduleMode.Month or ScheduleMode.Year)
        {
            Schedule.Clear();
            WeekDayHeaders.Clear();
            WeekRows.Clear();
            return;
        }

        // Помидорка: сгенерированные интервалы работа/перерыв выбранного типа.
        if (Mode == ScheduleMode.Pomodoro)
        {
            Schedule.Clear();
            WeekDayHeaders.Clear();
            WeekRows.Clear();
            BuildPomodoroDisplay();
            return;
        }

        var (windowStart, dayCount) = VisibilityWindow();
        var dayStart = DayStart ?? new TimeSpan(7, 0, 0);
        var planToday = PlanToday;

        // Фиксированные интервалы по план-дням окна: для обрезки/обтекания
        // наезжающих сдвинутых тасок (FixedTime не сдвигается, время плановое).
        var fixedByPlanDay = new Dictionary<DateTime, List<(TimeSpan Start, TimeSpan End)>>();
        for (var i = 0; i < dayCount; i++)
        {
            var planDay = windowStart.AddDays(i);
            var intervals = FixedIntervalsForPlanDay(planDay);
            if (intervals.Count > 0)
                fixedByPlanDay[planDay] = intervals;
        }

        // Разворот всех шаблонов в пункты на даты окна; ключ - план-день:
        // базовый старт до границы дня уходит в предыдущий день.
        var byDate = new Dictionary<DateTime, List<ScheduleItem>>();
        foreach (var t in TaskTemplates.Concat(OneTimeTasks))
        {
            // Базовое время - тот же разворот без сдвигов; отображаемое время
            // отличается от него только для сегодняшнего дня.
            var baseByDate = ScheduleExpander.Expand(t, windowStart, dayCount)
                .ToDictionary(x => x.Date, x => (x.Start, x.End));
            foreach (var (date, start, end) in ScheduleExpander.Expand(t, windowStart, dayCount, _dayOffset))
            {
                baseByDate.TryGetValue(date, out var baseTimes);
                var planDay = date;
                if (ScheduleExpander.TryParseTime(baseTimes.Item1, out var bs) && bs < dayStart)
                    planDay = date.AddDays(-1);
                if (!byDate.TryGetValue(planDay, out var list))
                    byDate[planDay] = list = new List<ScheduleItem>();

                ScheduleItem MakeItem(string startTime, string endTime, TimeSpan? sortKey = null) => new()
                {
                    Date = date,
                    PlanDay = planDay,
                    Template = t,
                    StartTime = startTime,
                    EndTime = endTime,
                    BaseStartTime = baseTimes.Item1,
                    BaseEndTime = baseTimes.Item2,
                    IsToday = planDay == planToday,
                    // Галочки относятся к своей дате: запись вчерашнего дня
                    // не должна помечать выполненными сегодняшний план.
                    IsDone = planDay == planToday && _dayOffset != null
                        && _dayOffset.Date == planToday.ToString("yyyy-MM-dd")
                        && _dayOffset.DoneTaskIds.Contains(t.Id),
                    SortKeyOverride = sortKey,
                };

                // Наезд на фиксированные таски: обрезка/обтекание (режим в
                // настройках). Перенесённый кусок сортируется по фактическому
                // месту - за фиксированной, а не по базовому старту таски.
                if (t.Type != TaskType.FixedTime
                    && ScheduleExpander.TryParseTime(start, out var shiftedStart)
                    && ScheduleExpander.TryParseTime(end, out var shiftedEnd)
                    && fixedByPlanDay.TryGetValue(planDay, out var fixedItems))
                {
                    var resolved = ScheduleExpander.ResolveFixedOverlap(shiftedStart, shiftedEnd, fixedItems, WrapAroundFixedTasks);
                    for (var p = 0; p < resolved.Count; p++)
                    {
                        var pieceStart = resolved[p].Start;
                        list.Add(MakeItem(
                            ScheduleExpander.FormatTime(pieceStart),
                            ScheduleExpander.FormatTime(resolved[p].End),
                            p == 0 ? null : pieceStart < dayStart ? pieceStart.Add(TimeSpan.FromHours(24)) : pieceStart));
                    }
                    continue;
                }
                list.Add(MakeItem(start, end));
            }
        }

        // Пометка идущей таски: одна и та же запись живёт и в Day-списке,
        // и в ячейках недельной сетки.
        foreach (var list in byDate.Values)
            foreach (var i in list)
                i.IsRunning = _runningTaskId != Guid.Empty
                    && i.Template.Id == _runningTaskId
                    && i.PlanDay == planToday;

        // Day view: пункты выбранного дня в порядке плана - по базовому (без
        // сдвигов) старту или, по настройке OrderByShiftedTime, по
        // отображаемому; ночные пункты (до границы дня) - в конец дня.
        // Сортировка по отображаемому времени может перемешивать таски, когда
        // сдвиг уводит их через соседей; FixedTime остаётся на своём
        // плановом месте. Таски без времени - в конце дня.
        Schedule.Clear();
        if (byDate.TryGetValue(SelectedDate.Date, out var dayItems))
        {
            foreach (var i in dayItems.OrderBy(DayOrderKey).ThenBy(DayOrderEndKey))
                Schedule.Add(i);
        }

        if (Mode == ScheduleMode.Week)
            BuildWeekGrid(windowStart, byDate);

        CheckCollapsedTasks(byDate, planToday);

        OnPropertyChanged(nameof(CustomConflictText));
    }

    // Схлопнутая в точку таска: её сдвинутый интервал целиком уехал во время
    // фиксированной таски и строгий режим отрезал всё. Разовое уведомление на
    // таску за день: состояние может держаться много пересчётов подряд.
    [ObservableProperty]
    private bool _isCollapseNoticeOpen;

    [ObservableProperty]
    private string _collapseNoticeText = string.Empty;

    [RelayCommand]
    private void OkCollapseNotice() => IsCollapseNoticeOpen = false;

    private DateTime _collapseCheckDate;
    private HashSet<Guid> _notifiedCollapseIds = new();

    private void CheckCollapsedTasks(Dictionary<DateTime, List<ScheduleItem>> byDate, DateTime planToday)
    {
        if (_collapseCheckDate != planToday)
        {
            _collapseCheckDate = planToday;
            _notifiedCollapseIds.Clear();
        }
        if (!byDate.TryGetValue(planToday, out var todayItems))
            return;
        var collapsed = todayItems
            .Where(i => i.CustomSource == null && i.Template.Type != TaskType.FixedTime
                && i.StartTime.Length > 0 && i.StartTime == i.EndTime)
            .Select(i => (Template: i.Template, Zero: i, Fixed: FindFixedItem(todayItems, i.StartTime)))
            .Distinct()
            .ToList();
        if (collapsed.Count == 0)
            return;
        var hasFresh = collapsed.Any(c => !_notifiedCollapseIds.Contains(c.Template.Id));
        foreach (var c in collapsed)
            _notifiedCollapseIds.Add(c.Template.Id);
        if (!hasFresh)
            return;
        // Каждая строка сама объясняет, что случилось: где осталась таска,
        // кто её сжал (фиксированная или события дня) и что было по плану.
        CollapseNoticeText = string.Join("\n", collapsed.Select(c => c.Fixed != null
            ? Strings.Format("CollapseFixed", c.Template.Name, c.Zero.StartTime,
                c.Fixed.Template.Name, c.Fixed.StartTime, c.Fixed.EndTime,
                c.Zero.BaseStartTime ?? "", c.Zero.BaseEndTime ?? "")
            : Strings.Format("CollapseShift", c.Template.Name, c.Zero.StartTime,
                c.Zero.BaseStartTime ?? "", c.Zero.BaseEndTime ?? "")));
        _ = ShowMessageAsync(() => IsCollapseNoticeOpen = true, null, CollapseNoticeText,
            OkCollapseNoticeCommand);
    }

    // Нулевой кусок в строгом режиме лежит на старте фиксированного интервала,
    // поэтому виновника находим по совпадению времени старта.
    private static ScheduleItem? FindFixedItem(List<ScheduleItem> items, string startTime)
        => items.FirstOrDefault(i => i.Template.Type == TaskType.FixedTime && i.StartTime == startTime);

    // Данные Custom-страницы в коллекциях шаблонов: Schedule — обёртки записей
    // страницы (CustomSource указывает на исходную запись), Week-сетка — через
    // общий BuildWeekGrid с датами текущей недели по дню недели записи.
    private void BuildCustomDisplay()
    {
        var page = SelectedCustomPage;
        if (page == null)
            return;

        ScheduleItem Wrap(CustomEntry e, DateTime date) => new()
        {
            Date = date,
            PlanDay = date,
            Template = new TaskTemplate { Id = e.Id, Name = e.Name, Type = TaskType.FixedTime },
            StartTime = e.StartTime,
            EndTime = e.EndTime,
            IsToday = date == PlanToday,
            IsDone = e.IsDone,
            CustomSource = e,
        };

        if (page.IsDayView)
        {
            // Все записи страницы, по времени старта; без времени — в конце.
            foreach (var e in page.Model.Entries
                         .Select(e => (Entry: e, Start: ParseTime(e.StartTime)))
                         .OrderBy(x => x.Start ?? TimeSpan.MaxValue))
                Schedule.Add(Wrap(e.Entry, SelectedDate.Date));
        }
        else if (page.IsWeekView)
        {
            var weekStart = WeekStart(SelectedDate.Date);
            var byDate = new Dictionary<DateTime, List<ScheduleItem>>();
            foreach (var e in page.Model.Entries)
            {
                if (!ScheduleExpander.TryParseTime(e.StartTime, out var s)
                    || !ScheduleExpander.TryParseTime(e.EndTime, out var t)
                    || t <= s)
                    continue;
                var date = weekStart.AddDays(((int)e.Day - (int)weekStart.DayOfWeek + 7) % 7);
                if (!byDate.TryGetValue(date, out var list))
                    byDate[date] = list = new List<ScheduleItem>();
                list.Add(Wrap(e, date));
            }
            BuildWeekGrid(weekStart, byDate);
        }
    }

    // Помидорный день: от границы дня (DayStart) на 24 часа вперёд циклы
    // "работа-перерыв" выбранного типа; обрезанный по границе дня хвост не
    // показывается, галочка выключена (состояние помидорки не хранится).
    private void BuildPomodoroDisplay()
    {
        var parts = PomodoroType.Split('-');
        if (parts.Length != 2
            || !int.TryParse(parts[0], out var work) || !int.TryParse(parts[1], out var rest)
            || work <= 0 || rest < 0)
            return;

        var day = SelectedDate.Date;
        var dayStart = DayStart ?? new TimeSpan(7, 0, 0);
        var dayEnd = dayStart.Add(TimeSpan.FromHours(24));
        var t = dayStart;
        var number = 1;
        while (t + TimeSpan.FromMinutes(work) <= dayEnd)
        {
            var workEnd = t + TimeSpan.FromMinutes(work);
            Schedule.Add(PomodoroItem(day, Strings.Format("PomodoroN", number), t, workEnd));
            number++;
            t = workEnd;
            if (rest == 0)
                continue;
            var breakEnd = t + TimeSpan.FromMinutes(rest);
            if (breakEnd > dayEnd)
                breakEnd = dayEnd;
            Schedule.Add(PomodoroItem(day, Strings.Get("Break"), t, breakEnd));
            t = breakEnd;
        }
    }

    private static ScheduleItem PomodoroItem(DateTime day, string name, TimeSpan start, TimeSpan end)
    {
        var text = ScheduleExpander.FormatTime(start);
        var endText = ScheduleExpander.FormatTime(end);
        return new ScheduleItem
        {
            Date = day,
            PlanDay = day,
            IsPomodoro = true,
            Template = new TaskTemplate { Id = Guid.NewGuid(), Name = name, Type = TaskType.FixedTime },
            StartTime = text,
            EndTime = endText,
            BaseStartTime = text,
            BaseEndTime = endText,
        };
    }

    // --- Week grid (horizontal timetable: days on top, time on the left) ---
    private void BuildWeekGrid(DateTime weekStart, Dictionary<DateTime, List<ScheduleItem>> byDate)
    {
        WeekDayHeaders.Clear();
        WeekRows.Clear();

        var dates = Enumerable.Range(0, 7).Select(i => weekStart.AddDays(i)).ToArray();
        foreach (var d in dates)
            WeekDayHeaders.Add(new WeekDayHeader
            {
                Name = $"{ShortDayName(d.DayOfWeek)} {d.Day}",
                Date = d,
            });
        _dayCellIndex = dates.Select((d, i) => (d, i)).ToDictionary(x => x.d, x => x.i);

        var rawByDay = new Dictionary<DateTime, List<(TimeSpan Start, TimeSpan End, ScheduleItem Item)>>();
        var dayStart = DayStart ?? new TimeSpan(7, 0, 0);
        foreach (var (date, items) in byDate)
        {
            // Бакет дня до начала недели (раннее утро первого дня) - не колонка сетки.
            if (date < weekStart || date >= weekStart.AddDays(7))
                continue;
            foreach (var item in items)
            {
                if (!ScheduleExpander.TryParseTime(item.StartTime, out var s)
                    || !ScheduleExpander.TryParseTime(item.EndTime, out var e))
                    continue;
                // Ночные пункты план-дня (базовый старт до границы дня) - в конец
                // дня, как в Day-списке: время сдвигаем на сутки вперёд, чтобы
                // они легли в нижние строки сетки, а не в её верх.
                if (ScheduleExpander.TryParseTime(item.BaseStartTime, out var bs) && bs < dayStart)
                {
                    s = s.Add(TimeSpan.FromHours(24));
                    e = e.Add(TimeSpan.FromHours(24));
                }
                AddInterval(rawByDay, date, s, e, item);
            }
        }

        if (rawByDay.Count == 0)
            return;

        var resolvedByDay = new Dictionary<DateTime, List<(TimeSpan Start, TimeSpan End, ScheduleItem Item)>>();
        foreach (var (date, tasks) in rawByDay)
            // ResolveDayWraps ищет перенос через полночь по порядку начала — задачи
            // должны идти по времени, иначе переносится всё, что идёт не по порядку.
            resolvedByDay[date] = ResolveDayWraps(tasks.OrderBy(x => x.Start).ThenBy(x => x.End).ToList());

        var all = resolvedByDay.Values.SelectMany(x => x).ToList();
        var min = all.Min(x => x.Start);
        var max = all.Max(x => x.End);

        var bounds = all
            .SelectMany(x => new[] { x.Start, x.End })
            .Where(t => t >= min && t <= max)
            .OrderBy(t => t)
            .Distinct()
            .ToList();

        for (int i = 0; i < bounds.Count - 1; i++)
        {
            var slotStart = bounds[i];
            var slotEnd = bounds[i + 1];
            var row = new WeekRow
            {
                TimeLabel = $"{FormatTime(slotStart)}-{FormatTime(slotEnd)}",
                DefaultLabel = $"{FormatTime(slotStart)}-{FormatTime(slotEnd)}",
            };
            foreach (var date in dates)
            {
                var cell = new WeekCell();
                if (resolvedByDay.TryGetValue(date, out var list))
                {
                    foreach (var (s, e, item) in list)
                    {
                        if (s < slotEnd && slotStart < e && !cell.Tasks.Contains(item))
                            cell.Tasks.Add(item);
                    }
                }
                row.Cells.Add(cell);
            }
            WeekRows.Add(row);
        }

        UpdateTimeLabels();
        UpdateColumnWidths();
        BuildPlacements(dates);
    }

    // Строит положения задач по строкам WeekRows: подряд идущие строки одной
    // задачи в колонке дня собираются в один placement со Span.
    private void BuildPlacements(DateTime[] dates)
    {
        var placements = new List<WeekTaskPlacement>[dates.Length];
        var open = new Dictionary<ScheduleItem, WeekTaskPlacement>[dates.Length];
        for (int c = 0; c < dates.Length; c++)
        {
            placements[c] = new List<WeekTaskPlacement>();
            open[c] = new Dictionary<ScheduleItem, WeekTaskPlacement>();
        }
        for (int r = 0; r < WeekRows.Count; r++)
            for (int c = 0; c < dates.Length; c++)
                foreach (var item in WeekRows[r].Cells[c].Tasks)
                {
                    if (open[c].TryGetValue(item, out var p))
                        p.Span++;
                    else
                    {
                        p = new WeekTaskPlacement { Task = item, Row = r, Span = 1 };
                        open[c][item] = p;
                        placements[c].Add(p);
                    }
                }
        WeekDayPlacements = placements;
    }

    // Колонка дня занимает минимум (60), но расширяется под самую длинную
    // таску в ней. Ширина считается через реальное измерение текста.
    private void UpdateColumnWidths()
    {
        for (int i = 0; i < WeekDayHeaders.Count; i++)
        {
            double w = 0;
            foreach (var row in WeekRows)
            {
                foreach (var task in row.Cells[i].Tasks)
                {
                    foreach (var line in task.Activity.Split('\n'))
                        w = Math.Max(w, MeasureText(line));
                }
            }
            var width = Math.Max(60, Math.Ceiling(w) + 16);
            WeekDayHeaders[i].ColumnWidth = width;
            foreach (var row in WeekRows)
                row.Cells[i].ColumnWidth = width;
        }
    }

    private static double MeasureText(string text, double fontSize = 11)
    {
        var ft = new FormattedText(text, System.Globalization.CultureInfo.CurrentCulture,
            FlowDirection.LeftToRight, new Typeface(FontFamily.Default), fontSize, Brushes.Black);
        return ft.Width;
    }

    // Столбец Time подстраивается под выбранный день: строка показывает
    // времена тасок этого дня, а если в этот день на строке ничего нет — пусто.
    // Без выбранной таски — общие интервалы строки по всем дням.
    private void UpdateTimeLabels()
    {
        var date = SelectedItem?.PlanDay;
        var useDay = date != null
            && _dayCellIndex != null
            && _dayCellIndex.ContainsKey(date.Value)
            && !string.IsNullOrEmpty(SelectedItem!.StartTime);

        foreach (var header in WeekDayHeaders)
            header.IsSelected = useDay && header.Date == date;

        if (_dayCellIndex == null)
            return;

        foreach (var row in WeekRows)
        {
            if (!useDay)
            {
                row.TimeLabel = row.DefaultLabel;
                continue;
            }

            var cell = row.Cells[_dayCellIndex[date!.Value]];
            row.TimeLabel = string.Join("+", cell.Tasks
                .Select(t => $"{t.StartTime}-{t.EndTime}")
                .Distinct());
        }
    }

    // A day's tasks that run past midnight wrap: once a task starts earlier than the
    // previous one, the day has rolled into the next one — shift everything forward 24h.
    private static List<(TimeSpan Start, TimeSpan End, ScheduleItem Item)> ResolveDayWraps(
        List<(TimeSpan Start, TimeSpan End, ScheduleItem Item)> tasks)
    {
        var result = new List<(TimeSpan, TimeSpan, ScheduleItem)>(tasks.Count);
        var offset = TimeSpan.Zero;
        TimeSpan? prevRawStart = null;
        foreach (var (start, end, item) in tasks)
        {
            if (prevRawStart != null && start < prevRawStart.Value)
                offset += TimeSpan.FromHours(24);
            result.Add((start + offset, end + offset, item));
            prevRawStart = start;
        }
        return result;
    }

    private static void AddInterval(
        Dictionary<DateTime, List<(TimeSpan Start, TimeSpan End, ScheduleItem Item)>> map,
        DateTime date, TimeSpan start, TimeSpan end, ScheduleItem item)
    {
        if (end <= start)
            return;
        if (!map.TryGetValue(date, out var list))
            map[date] = list = new List<(TimeSpan, TimeSpan, ScheduleItem)>();
        list.Add((start, end, item));
    }

    private static string FormatTime(TimeSpan t)
        => $"{(int)t.TotalHours % 24:00}:{t.Minutes:00}";

    private static string ShortDayName(DayOfWeek day) => day switch
    {
        DayOfWeek.Monday => Strings.Get("Mon"),
        DayOfWeek.Tuesday => Strings.Get("Tue"),
        DayOfWeek.Wednesday => Strings.Get("Wed"),
        DayOfWeek.Thursday => Strings.Get("Thu"),
        DayOfWeek.Friday => Strings.Get("Fri"),
        DayOfWeek.Saturday => Strings.Get("Sat"),
        _ => Strings.Get("Sun"),
    };

    // --- Navigation commands ---
    [RelayCommand]
    private void PreviousPeriod() => ShiftPeriod(-1);

    // Кнопка "Добавить после" в нижней панели: работает по выделенной таске,
    // как "Редактировать". Форма новой задачи с началом = конец выделенной
    // таски, днями её варианта и концом = старт следующего пункта дня.
    // Время берётся базовое (плановое): отображаемое на сегодня отличается
    // сдвигом дня, и оно вшилось бы в шаблон как его плановое время, а таска
    // легла по порядку плана не после выделенной.
    [RelayCommand]
    private void AddTaskAfterSelected()
    {
        if (SelectedItem == null || SelectedItem.CustomSource != null)
            return;
        AddTaskAfter(SelectedItem);
    }

    private void AddTaskAfter(ScheduleItem item)
    {
        OpenNewTask();
        var current = TimeVariants[0];
        var variant = ScheduleExpander.VariantForDay(item.Template, item.Date.DayOfWeek);
        current.StartText = item.BaseEndTime;
        if (variant != null)
            current.SetDays(variant.Days);
        var index = Schedule.IndexOf(item);
        for (var i = index + 1; index >= 0 && i < Schedule.Count; i++)
        {
            var next = Schedule[i];
            if (next.PlanDay != item.PlanDay
                || !ScheduleExpander.TryParseTime(next.BaseStartTime, out var nextStart))
                continue;
            // Конец подставляем, только если следующий позже конца текущей:
            // иначе (пересечение, сдвиги) получился бы конец раньше начала.
            if (ScheduleExpander.TryParseTime(item.BaseEndTime, out var end) && nextStart > end)
                current.EndText = next.BaseStartTime;
            break;
        }
    }


    // Свап соседних тасок дня: пара меняется местами, каждая сохраняет свою
    // длительность. Таска, уходящая вниз, встаёт под конец слота соседа,
    // уходящая вверх — на его старт; соседу достаётся освободившийся край
    // (10:30-11:00 и 11:00-12:00 -> 10:30-11:30 и 11:30-12:00).
    // Меняются плановые времена, как в сдвиге цепочки: перестановка пишется
    // в вариант шаблона в БД и переносится на другие дни.
    [RelayCommand]
    private void SwapTaskUp() => SwapTask(down: false);

    [RelayCommand]
    private void SwapTaskDown() => SwapTask(down: true);

    private void SwapTask(bool down)
    {
        var item = SelectedItem;
        if (item == null || item.CustomSource != null)
            return;
        var index = Schedule.IndexOf(item);
        var neighbourIndex = down ? index + 1 : index - 1;
        if (index < 0 || neighbourIndex < 0 || neighbourIndex >= Schedule.Count)
            return;
        var other = Schedule[neighbourIndex];
        if (other.PlanDay != item.PlanDay)
            return;

        var (start, itemEnd0) = BaseInterval(item);
        var (otherStart, otherEnd0) = BaseInterval(other);
        if (start == null || otherStart == null)
            return;
        // Таска через полночь: конец меньше старта — длительность за полночь.
        var itemEnd = itemEnd0 == null ? TimeSpan.MinValue
            : itemEnd0.Value <= start.Value ? itemEnd0.Value.Add(TimeSpan.FromHours(24)) : itemEnd0.Value;
        var otherEnd = otherEnd0 == null ? TimeSpan.MinValue
            : otherEnd0.Value <= otherStart.Value ? otherEnd0.Value.Add(TimeSpan.FromHours(24)) : otherEnd0.Value;
        var itemDuration = itemEnd - start.Value;
        var otherDuration = otherEnd - otherStart.Value;
        if (itemDuration <= TimeSpan.Zero || otherDuration <= TimeSpan.Zero)
            return;

        var (newItemStart, newOtherStart) = down
            ? (otherEnd - itemDuration, start.Value)
            : (otherStart.Value, otherStart.Value + itemDuration);

        var itemVariant = VariantWithInterval(item.Template, start.Value, itemEnd);
        var otherVariant = VariantWithInterval(other.Template, otherStart.Value, otherEnd);
        if (itemVariant == null || otherVariant == null)
            return;

        itemVariant.StartTime = ScheduleExpander.FormatTime(newItemStart);
        itemVariant.EndTime = ScheduleExpander.FormatTime(newItemStart + itemDuration);
        otherVariant.StartTime = ScheduleExpander.FormatTime(newOtherStart);
        otherVariant.EndTime = ScheduleExpander.FormatTime(newOtherStart + otherDuration);

        if (_db != null && !ReferenceEquals(item.Template, other.Template))
            _db.TaskTemplates.UpdateRangeAsync([item.Template, other.Template]).GetAwaiter().GetResult();
        RegenerateSchedule();
        // После RegenerateSchedule ссылки устаревают — выделяем таску заново,
        // чтобы можно было двигать её дальше по нескольку раз подряд.
        var moved = Schedule.FirstOrDefault(i =>
            i.Template.Id == item.Template.Id && i.Date == item.Date && i.PlanDay == item.PlanDay);
        if (moved != null)
            SelectedItem = moved;
    }

    // Вариант шаблона, дающий базовый интервал пункта расписания.
    private static TaskTimeVariant? VariantWithInterval(TaskTemplate template, TimeSpan start, TimeSpan end)
        => template.DayTimes.FirstOrDefault(v =>
        {
            var (s, e) = ScheduleExpander.VariantInterval(template, v);
            return s == start && e == end;
        });

    [RelayCommand]
    private void NextPeriod() => ShiftPeriod(1);

    [RelayCommand]
    private void GoToToday() => SelectedDate = PlanToday;

    private void ShiftPeriod(int direction)
    {
        SelectedDate = Mode switch
        {
            ScheduleMode.Day => SelectedDate.AddDays(direction),
            ScheduleMode.Week => SelectedDate.AddDays(7 * direction),
            ScheduleMode.Month => SelectedDate.AddMonths(direction),
            ScheduleMode.Year => SelectedDate.AddYears(direction),
            ScheduleMode.Pomodoro => SelectedDate.AddDays(direction),
            _ => SelectedDate,
        };
    }
}
