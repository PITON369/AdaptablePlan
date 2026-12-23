using System;
using System.Collections.Generic;
using System.Linq;
using AdaptablePlan.Core.Models;

namespace AdaptablePlan.Core.Data;

// Разворот повторяющихся шаблонов в пункты на конкретные даты.
// Чистые функции без состояния — используются VM и проверкой конфликтов.
public static class ScheduleExpander
{
    // Якорь чётности недель для WeekInterval > 1 (понедельник).
    private static readonly DateTime WeekAnchor = new(2024, 1, 1);

    public static bool TryParseTime(string? text, out TimeSpan time)
    {
        time = default;
        if (string.IsNullOrWhiteSpace(text))
            return false;
        var parts = text.Trim().Split(':');
        if (parts.Length is < 1 or > 2)
            return false;
        // Минуты можно не указывать ("9", "09:") - считаются нулём.
        if (!int.TryParse(parts[0], out var hours))
            return false;
        var minutes = 0;
        if (parts.Length == 2 && parts[1].Length > 0 && !int.TryParse(parts[1], out minutes))
            return false;
        if (hours is < 0 or > 23 || minutes is < 0 or > 59)
            return false;
        time = new TimeSpan(hours, minutes, 0);
        return true;
    }

    // Интервал варианта: конец = EndTime либо Start + DurationMinutes.
    public static (TimeSpan? Start, TimeSpan? End) VariantInterval(TaskTemplate t, TaskTimeVariant v)
    {
        if (!TryParseTime(v.StartTime, out var start))
            return (null, null);
        var end = TryParseTime(v.EndTime, out var e) ? (TimeSpan?)e
            : t.DurationMinutes > 0 ? start + TimeSpan.FromMinutes(t.DurationMinutes) : null;
        if (end == null)
            return (start, null);
        var en = end.Value;
        if (en <= start)
            en = en.Add(TimeSpan.FromHours(24));
        return (start, en);
    }

    // Вариант, действующий на заданный день (нет — задача в этот день не выполняется).
    public static TaskTimeVariant? VariantForDay(TaskTemplate t, DayOfWeek day)
        => t.DayTimes.FirstOrDefault(v => v.Days.Contains(day));

    public static (TimeSpan? Start, TimeSpan? End) IntervalForDay(TaskTemplate t, DayOfWeek day)
    {
        var v = VariantForDay(t, day);
        return v == null ? (null, null) : VariantInterval(t, v);
    }

    public static string FormatTime(TimeSpan t)
        => $"{(int)t.TotalHours % 24:00}:{t.Minutes:00}";

    private static RecurrenceKind EffectiveKind(TaskTemplate t)
        => t.Type == TaskType.OneTime ? RecurrenceKind.Once : t.Kind;

    // Самый ранний по началу вариант — время для Monthly/Yearly/Once и для
    // дней без подходящего варианта у Daily.
    private static TaskTimeVariant? EarliestVariant(TaskTemplate t)
        => t.DayTimes
            .Where(v => TryParseTime(v.StartTime, out _))
            .OrderBy(v => TryParseTime(v.StartTime, out var ts) ? ts : TimeSpan.MaxValue)
            .FirstOrDefault();

    private static DateTime MondayOf(DateTime d)
        => d.Date.AddDays(-(((int)d.DayOfWeek + 6) % 7));

    // Разворот шаблона в пункты на дни диапазона [firstDay, firstDay+dayCount).
    // Пункт без времени — Start/End пустые строки. dayOffset применяется только
    // к своей дате и только к задачам без фиксированного времени.
    public static List<(DateTime Date, string Start, string End)> Expand(TaskTemplate t, DateTime firstDay, int dayCount, DayOffset? dayOffset = null)
    {
        var result = new List<(DateTime, string, string)>();
        var kind = EffectiveKind(t);
        var anchor = t.StartDate ?? t.Date;

        for (int i = 0; i < dayCount; i++)
        {
            var date = firstDay.AddDays(i);
            if (t.StartDate is DateTime sd && date < sd.Date)
                continue;
            if (t.EndDate is DateTime ed && date > ed.Date)
                continue;

            var occurs = kind switch
            {
                RecurrenceKind.Once => t.Date is DateTime d && d.Date == date,
                RecurrenceKind.Daily => true,
                RecurrenceKind.Weekly => VariantForDay(t, date.DayOfWeek) != null
                    && Mod(((MondayOf(date) - MondayOf(anchor ?? WeekAnchor)).Days) / 7, Math.Max(1, t.WeekInterval)) == 0,
                RecurrenceKind.Monthly => anchor is DateTime am && date >= am.Date && date.Day == am.Day,
                RecurrenceKind.Yearly => anchor is DateTime ay && date >= ay.Date
                    && date.Month == ay.Month && date.Day == ay.Day,
                _ => false,
            };
            if (!occurs)
                continue;

            var variant = kind == RecurrenceKind.Weekly
                ? VariantForDay(t, date.DayOfWeek)
                : VariantForDay(t, date.DayOfWeek) ?? EarliestVariant(t);
            string start = string.Empty, end = string.Empty;
            if (variant != null)
            {
                var (s, e) = VariantInterval(t, variant);
                if (s != null)
                {
                    // Сдвиг каждого края - по точке этого края: событие внутри
                    // интервала таски двигает конец отдельно (фактический конец
                    // завершённой таски всегда равен её событию завершения).
                    var shiftedStart = s.Value + TimeSpan.FromMinutes(ShiftMinutes(s.Value, date, t, dayOffset));
                    start = FormatTime(Normalize(shiftedStart));
                    if (e != null)
                    {
                        var shiftedEnd = e.Value + TimeSpan.FromMinutes(ShiftMinutes(e.Value, date, t, dayOffset));
                        // События между краями могут сжать интервал в ноль или
                        // сделать его отрицательным - такой пункт схлопывается
                        // в точку, а не растягивается через полночь.
                        if (shiftedEnd <= shiftedStart)
                            shiftedEnd = shiftedStart;
                        end = FormatTime(Normalize(shiftedEnd));
                    }
                }
            }
            result.Add((date, start, end));
        }
        return result;
    }

    // Накопительный сдвиг от событий дня: событие действует на таски, чей
    // базовый старт не раньше его точки. FixedTime не сдвигается никогда.
    private static int ShiftMinutes(TimeSpan baseStart, DateTime date, TaskTemplate t, DayOffset? dayOffset)
    {
        if (dayOffset == null || dayOffset.Date != date.ToString("yyyy-MM-dd") || t.Type == TaskType.FixedTime)
            return 0;
        return dayOffset.CumulativeShift((int)baseStart.TotalMinutes);
    }

    // Сдвиг может увести время в предыдущие сутки — тогда показываем его
    // как время прошедшей ночи (23:xx), а не отрицательное.
    private static TimeSpan Normalize(TimeSpan t)
        => t < TimeSpan.Zero ? t.Add(TimeSpan.FromHours(24)) : t;

    private static int Mod(int x, int m)
        => ((x % m) + m) % m;

    // Пересечение сдвинутой таски с фиксированными тасками план-дня.
    // Строгий режим: у таски остаётся только то, что до фиксированной,
    // съеденное пропадает; начавшаяся уже внутри таска пропускается - точка
    // на старте фиксированной. Обтекание: часть до фиксированной остаётся,
    // съеденное пропадает, остаток встаёт сразу после конца фиксированной
    // одним куском; целиком уехавшая внутрь встаёт целиком сразу после
    // конца фиксированной, нулевой кусок остаётся точкой на её старте.
    public static List<(TimeSpan Start, TimeSpan End)> ResolveFixedOverlap(
        TimeSpan start, TimeSpan end, IReadOnlyList<(TimeSpan Start, TimeSpan End)> fixedIntervals, bool wrap)
    {
        // Перенос через полночь - только когда конец строго меньше начала;
        // равные края - вырожденный нулевой интервал (посдвигово обрезанная
        // таска), его за полночь растягивать нельзя.
        var e = end < start ? end.Add(TimeSpan.FromHours(24)) : end;
        var pieces = new List<(TimeSpan, TimeSpan)> { (start, e) };
        foreach (var (fs, fe) in fixedIntervals.OrderBy(f => f.Start))
        {
            var fEnd = fe <= fs ? fe.Add(TimeSpan.FromHours(24)) : fe;
            for (var i = pieces.Count - 1; i >= 0; i--)
            {
                var (ps, pe) = pieces[i];
                if (ps >= fEnd || pe <= fs)
                    continue;
                if (!wrap)
                {
                    if (ps >= fs)
                    {
                        // Началась внутри фиксированной: пропуск - точка на её
                        // старте (след схлопнувшейся таски), съеденное пропадает.
                        pieces[i] = (fs, fs);
                    }
                    else
                    {
                        pieces[i] = (ps, fs);
                    }
                    continue;
                }
                if (ps < fs)
                {
                    // Часть до фиксированной остаётся, съеденное пропадает.
                    pieces[i] = (ps, fs);
                    if (pe > fEnd)
                        pieces.Add((fEnd, pe));
                    continue;
                }
                pieces.RemoveAt(i);
                if (pe > fEnd)
                    pieces.Add((fEnd, pe));
                else if (pe > ps)
                    // Целиком уехавшая внутрь фиксированной встаёт целиком
                    // сразу после её конца - длительность сохраняется.
                    pieces.Add((fEnd, fEnd + (pe - ps)));
                else
                    pieces.Add((fs, fs));
            }
        }
        return pieces;
    }
}
