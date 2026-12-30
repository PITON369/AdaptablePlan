using AdaptablePlan.Core.Data;
using AdaptablePlan.Core.Models;
using AdaptablePlan.UI.Localization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace AdaptablePlan.UI.ViewModels;

// Экран "Планы" (цели и задачи): общие план месяца и план года,
// показываются сразу в режимах Month и Year.
public partial class MainWindowViewModel
{
    public const int MinPlanRetentionMonths = 1;
    public const int MaxPlanRetentionMonths = 12;

    public PlanPageViewModel? MonthPlan { get; private set; }
    public PlanPageViewModel? YearPlan { get; private set; }

    // "Через сколько месяцев удалять старые планы" - строкой: разбор только
    // через TryParse, иначе привязка TextBox к числу падает на мусоре.
    [ObservableProperty]
    private string _planRetentionMonthsText = "6";

    private int _planRetentionMonths = 6;

    public int PlanRetentionMonths => _planRetentionMonths;

    partial void OnPlanRetentionMonthsTextChanged(string value)
    {
        if (!int.TryParse(value, out var months))
            return;
        months = Math.Clamp(months, MinPlanRetentionMonths, MaxPlanRetentionMonths);
        if (months == _planRetentionMonths)
            return;
        _planRetentionMonths = months;
        SaveAppearance();
    }

    public PlanPageViewModel? CurrentPlan
        => Mode == ScheduleMode.Month ? MonthPlan : YearPlan;

    // Заголовок плана: "План месяца ноябрь" / "План года 2026"
    // (по выбранной дате). Сетка недель плана месяца тоже следует за ней.
    public string CurrentPlanTitle
    {
        get
        {
            if (CurrentPlan == null)
                return string.Empty;
            return CurrentPlan == MonthPlan
                ? Strings.Format("PlanMonthName",
                    SelectedDate.ToString("MMMM", new CultureInfo(Strings.Language)))
                : Strings.Format("PlanYearName", SelectedDate.Year);
        }
    }

    // Строки сетки недель плана месяца - реальные недели месяца SelectedDate,
    // дни вне месяца скрыты.
    public IReadOnlyList<PlanMonthWeekViewModel> PlanWeeks
    {
        get
        {
            if (_monthGridWeeks == null)
                RebuildMonthPlanGrid();
            return _monthGridWeeks!;
        }
    }

    private List<PlanMonthWeekViewModel> _monthGridWeeks = new();

    private void RebuildMonthPlanGrid()
    {
        RemoveOldPlans();
        var monthList = new List<PlanMonthWeekViewModel>();
        var plan = MonthPlan;
        if (plan != null)
        {
            var first = new DateTime(SelectedDate.Year, SelectedDate.Month, 1);
            // Сдвиг 1-го числа от понедельника (сетка всегда Пн..Вс).
            var offset = ((int)first.DayOfWeek + 6) % 7;
            var daysInMonth = DateTime.DaysInMonth(first.Year, first.Month);
            var weekCount = (offset + daysInMonth + 6) / 7;
            var gridStart = first.AddDays(-offset);
            for (var w = 1; w <= weekCount; w++)
            {
                var days = new List<PlanMonthDayViewModel>();
                for (var i = 0; i < 7; i++)
                {
                    var date = gridStart.AddDays(7 * (w - 1) + i);
                    if (date.Month != first.Month)
                    {
                        days.Add(new PlanMonthDayViewModel(null, null, null));
                        continue;
                    }
                    var cell = plan.Model.DayPlans.FirstOrDefault(c => c.Date.Date == date);
                    days.Add(new PlanMonthDayViewModel(date, cell ?? new PlanDateCell { Date = date }, plan));
                }
                monthList.Add(new PlanMonthWeekViewModel(w, days));
            }
        }
        _monthGridWeeks = monthList;
        OnPropertyChanged(nameof(PlanWeeks));
    }

    private static int MonthIndex(DateTime date) => date.Year * 12 + date.Month - 1;

    // Планы на даты старше указанного числа месяцев (текущий месяц и более
    // свежие остаются); удаляются при смене месяца и по кнопке.
    private bool RemoveOldPlans()
    {
        var plan = MonthPlan;
        if (plan == null)
            return false;
        var limit = MonthIndex(PlanToday) - _planRetentionMonths;
        if (plan.Model.DayPlans.RemoveAll(c => MonthIndex(c.Date) <= limit) == 0)
            return false;
        SavePlanPage(plan);
        return true;
    }

    [RelayCommand]
    private void CleanupOldPlans()
    {
        if (RemoveOldPlans() && Mode == ScheduleMode.Month)
            RebuildMonthPlanGrid();
    }

    private void LoadPlanPages(IAdaptablePlanDb db)
    {
        var pages = db.PlanPages.GetAllAsync().GetAwaiter().GetResult().ToList();
        foreach (var kind in new[] { PlanPageKind.Month, PlanPageKind.Year })
        {
            if (pages.Any(p => p.Kind == kind))
                continue;
            var page = DefaultPlanPages().First(p => p.Kind == kind);
            db.PlanPages.InsertAsync(page).GetAwaiter().GetResult();
            pages.Add(page);
        }
        ApplyPlanPages(pages);
    }

    private void ApplyPlanPages(IEnumerable<PlanPage> pages)
    {
        MonthPlan = null;
        YearPlan = null;
        foreach (var p in pages)
        {
            if (p.Kind == PlanPageKind.Month)
                MonthPlan = new PlanPageViewModel(p, SavePlanPage);
            else
                YearPlan = new PlanPageViewModel(p, SavePlanPage);
        }
        OnPropertyChanged(nameof(MonthPlan));
        OnPropertyChanged(nameof(YearPlan));
        OnPropertyChanged(nameof(CurrentPlan));
        RebuildMonthPlanGrid();
    }

    private void SavePlanPage(PlanPageViewModel page)
    {
        page.Model.DayPlans.RemoveAll(c => c.Items.Count == 0);
        _db?.PlanPages.UpdateAsync(page.Model).GetAwaiter().GetResult();
    }

    private static List<PlanPage> DefaultPlanPages() =>
        new[] { PlanPageKind.Month, PlanPageKind.Year }.Select(kind => new PlanPage
        {
            Id = Guid.NewGuid(),
            Kind = kind,
            Spheres = new (string LocKey, string Name)[]
                {
                    ("SphereProfession", "Профессия"),
                    ("SphereHealth", "Здоровье"),
                    ("SphereSport", "Спорт"),
                    ("SphereFamily", "Семья"),
                    ("SphereEducation", "Самообразование"),
                    ("SphereLanguage", "Язык"),
                    ("SphereOther", "Прочее"),
                }
                .Select(t => new PlanSphere { Id = Guid.NewGuid(), LocKey = t.LocKey, Name = t.Name })
                .ToList(),
        }).ToList();
}
