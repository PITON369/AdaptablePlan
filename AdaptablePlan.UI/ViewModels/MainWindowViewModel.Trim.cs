using AdaptablePlan.Core.Data;
using AdaptablePlan.Core.Models;
using AdaptablePlan.UI.Localization;
using AdaptablePlan.UI.Models;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace AdaptablePlan.UI.ViewModels;

// Кнопки "Уплотнить план" и "Уплотнить сдвиг": сжимают промежутки между
// нефиксированными тасками дня. Фиксированные таски остаются на месте, и
// промежуток перед ними закрыть нельзя - про него выводится сообщение.
public partial class MainWindowViewModel
{
    [ObservableProperty]
    private bool _isCompactNoticeOpen;

    [ObservableProperty]
    private string _compactNoticeText = string.Empty;

    [RelayCommand]
    private void OkCompactNotice() => IsCompactNoticeOpen = false;

    public bool CanCompactShift => Mode == ScheduleMode.Day && SelectedDate.Date == PlanToday;

    private int DayStartMinutes => (int)(DayStart ?? new TimeSpan(7, 0, 0)).TotalMinutes;

    // Минуты времени hh:mm на шкале планового дня: раннее утро до границы
    // дня (и время, в которое таску сдвинуло за полночь) идёт в конец дня.
    private int TimelineMinutes(string? text)
    {
        if (!ScheduleExpander.TryParseTime(text, out var t))
            return -1;
        var m = (int)t.TotalMinutes;
        return m < DayStartMinutes ? m + 24 * 60 : m;
    }

    private int ToTimeline(TimeSpan t)
    {
        var m = (int)t.TotalMinutes;
        return m < DayStartMinutes ? m + 24 * 60 : m;
    }

    private static string CompactBlockedLine(string name, ScheduleItem item)
        => Strings.Format("CompactBlocked", name,
            item.BaseStartTime, item.BaseEndTime, item.StartTime, item.EndTime);

    private void ShowCompactNotice(List<string> blocked)
    {
        if (blocked.Count == 0)
            return;
        CompactNoticeText = string.Join("\n", blocked);
        _ = ShowMessageAsync(() => IsCompactNoticeOpen = true, null, CompactNoticeText,
            OkCompactNoticeCommand);
    }

    // Плановое уплотнение выбранного дня: меняются времена вариантов шаблонов
    // (как Выше/Ниже), поэтому сдвигаются все дни этого варианта времени.
    [RelayCommand]
    private void CompactPlan()
    {
        if (Mode != ScheduleMode.Day)
            return;

        var entries = new List<(ScheduleItem Item, TimeSpan BaseStart, TimeSpan BaseEnd, int Start, int End)>();
        var seen = new HashSet<string>();
        foreach (var item in Schedule)
        {
            if (item.CustomSource != null || string.IsNullOrEmpty(item.BaseStartTime))
                continue;
            if (!seen.Add($"{item.Template.Id}|{item.Date:yyyy-MM-dd}|{item.BaseStartTime}|{item.BaseEndTime}"))
                continue;
            var (baseStart, baseEnd) = BaseInterval(item);
            if (baseStart == null || baseEnd == null)
                continue;
            entries.Add((item, baseStart.Value, baseEnd.Value,
                ToTimeline(baseStart.Value), ToTimeline(baseEnd.Value)));
        }

        int? cursor = null;
        var blocked = new List<string>();
        var changed = new Dictionary<Guid, TaskTemplate>();
        foreach (var e in entries.OrderBy(x => x.Start).ThenBy(x => x.End))
        {
            if (e.Item.Template.Type == TaskType.FixedTime)
            {
                if (cursor != null && e.Start > cursor.Value)
                    blocked.Add(CompactBlockedLine(e.Item.Template.Name, e.Item));
                cursor = cursor == null ? e.End : Math.Max(cursor.Value, e.End);
                continue;
            }
            if (cursor == null)
            {
                cursor = e.End;
                continue;
            }
            if (e.Start > cursor.Value)
            {
                var duration = e.End - e.Start;
                var newStart = cursor.Value;
                var newEnd = newStart + duration;
                var template = e.Item.Template;
                var variant = ScheduleExpander.VariantForDay(template, e.Item.Date.DayOfWeek)
                    ?? VariantWithInterval(template, e.BaseStart, e.BaseEnd);
                if (variant != null)
                {
                    variant.StartTime = ScheduleExpander.FormatTime(TimeSpan.FromMinutes(newStart));
                    variant.EndTime = ScheduleExpander.FormatTime(TimeSpan.FromMinutes(newEnd));
                    changed[template.Id] = template;
                    cursor = newEnd;
                    continue;
                }
            }
            cursor = Math.Max(cursor.Value, e.End);
        }

        if (changed.Count > 0)
        {
            _db?.TaskTemplates.UpdateRangeAsync(changed.Values.ToList()).GetAwaiter().GetResult();
            RegenerateSchedule();
        }
        ShowCompactNotice(blocked);
    }

    private sealed class ShiftTrimEntry
    {
        public ScheduleItem Item { get; init; } = null!;
        public bool IsFixed { get; init; }
        public bool IsDone { get; init; }
        public bool IsRunning { get; init; }
        public int Start { get; init; }
        public int End { get; init; }
        public int BaseStartMinutes { get; init; }
        public int BaseEndMinutes { get; init; }
    }

    // Логические таски дня: куски после обтекания фиксированных собираются
    // в одну запись (начало - самый ранний кусок, конец - самый поздний).
    private List<ShiftTrimEntry> BuildShiftTrimEntries()
    {
        var groups = new Dictionary<string, List<ScheduleItem>>();
        foreach (var item in Schedule)
        {
            if (item.CustomSource != null || item.PlanDay != SelectedDate.Date)
                continue;
            if (!ScheduleExpander.TryParseTime(item.StartTime, out _))
                continue;
            var key = $"{item.Template.Id}|{item.Date:yyyy-MM-dd}|{item.BaseStartTime}|{item.BaseEndTime}";
            if (!groups.TryGetValue(key, out var list))
                groups[key] = list = new List<ScheduleItem>();
            list.Add(item);
        }

        var entries = new List<ShiftTrimEntry>();
        foreach (var list in groups.Values)
        {
            var first = list[0];
            var start = int.MaxValue;
            var end = int.MinValue;
            foreach (var item in list)
            {
                var s = TimelineMinutes(item.StartTime);
                var t = TimelineMinutes(item.EndTime);
                if (s < 0 || t < 0)
                    continue;
                if (t < s)
                    t += 24 * 60;
                start = Math.Min(start, s);
                end = Math.Max(end, t);
            }
            if (start == int.MaxValue)
                continue;
            var (baseStart, baseEnd) = BaseInterval(first);
            entries.Add(new ShiftTrimEntry
            {
                Item = first,
                IsFixed = first.Template.Type == TaskType.FixedTime,
                IsDone = list.Any(x => x.IsDone),
                IsRunning = list.Any(x => x.IsRunning),
                Start = start,
                End = end,
                BaseStartMinutes = baseStart == null ? 0 : (int)baseStart.Value.TotalMinutes,
                BaseEndMinutes = baseEnd == null ? 0 : (int)baseEnd.Value.TotalMinutes,
            });
        }
        return entries.OrderBy(e => e.Start).ThenBy(e => e.End).ToList();
    }

    // Сдвиговое уплотнение сегодняшнего план-дня: событиями дня подтягиваются
    // нефиксированные таски после идущей (или все, если ничего не идёт);
    // выполненные, идущая и фиксированные остаются на месте.
    [RelayCommand]
    private async Task CompactShift()
    {
        if (!CanCompactShift)
            return;

        var entries = BuildShiftTrimEntries();
        if (entries.Count == 0)
            return;

        var runningIndex = entries.FindIndex(e => e.IsRunning);
        var blocked = new List<string>();
        var added = new List<(int TimeMinutes, int DeltaMinutes)>();
        int? cursor = null;

        int ShiftAt(int baseMinutes)
            => added.Where(a => a.TimeMinutes <= baseMinutes).Sum(a => a.DeltaMinutes);

        for (var i = 0; i < entries.Count; i++)
        {
            var e = entries[i];
            if (e.IsFixed)
            {
                if (cursor != null && e.Start > cursor.Value)
                    blocked.Add(CompactBlockedLine(e.Item.Template.Name, e.Item));
                cursor = cursor == null ? e.End : Math.Max(cursor.Value, e.End);
                continue;
            }
            var canShift = e.Item.Date.Date == SelectedDate.Date;
            var s = e.Start + (canShift ? ShiftAt(e.BaseStartMinutes) : 0);
            var t = e.End + (canShift ? ShiftAt(e.BaseEndMinutes) : 0);
            if (e.IsDone || e.IsRunning || runningIndex >= 0 && i <= runningIndex || !canShift)
            {
                cursor = cursor == null ? t : Math.Max(cursor.Value, t);
                continue;
            }
            if (cursor == null)
            {
                cursor = t;
                continue;
            }
            if (s > cursor.Value)
            {
                added.Add((e.BaseStartMinutes, cursor.Value - s));
                cursor = cursor.Value + (t - s);
                continue;
            }
            cursor = Math.Max(cursor.Value, t);
        }

        if (added.Count > 0)
        {
            EnsureDayRecord();
            foreach (var a in added)
                _dayOffset!.Events.Add(new DayShiftEvent { TimeMinutes = a.TimeMinutes, DeltaMinutes = a.DeltaMinutes });
            RegenerateSchedule();
            await SaveDayOffsetAsync();
        }
        ShowCompactNotice(blocked);
    }
}
