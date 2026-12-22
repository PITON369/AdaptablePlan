using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AdaptablePlan.Core.Models;

namespace AdaptablePlan.Core.Data;

// Дневной бэкап: при первом запуске за день копирует данные активного
// провайдера (Mongo на сервере) в локальный SQLite-файл. Дата последнего
// бэкапа хранится в файле-маркере рядом с базой (<путь>.backup-stamp).
public static class SqliteBackup
{
    public static async Task BackupTodayAsync(IAdaptablePlanDb source, string sqlitePath, CancellationToken ct = default)
    {
        var stampPath = sqlitePath + ".backup-stamp";
        var today = DateTime.Today.ToString("yyyy-MM-dd");
        if (File.Exists(stampPath) && File.ReadAllText(stampPath).Trim() == today)
            return;

        var templates = await source.TaskTemplates.GetAllAsync(ct);
        var entries = await source.ScheduleEntries.GetAllAsync(ct);
        var pages = await source.CustomPages.GetAllAsync(ct);
        var dayOffsets = await source.DayOffsets.GetAllAsync(ct);
        var users = await source.Users.GetAllAsync(ct);

        using var target = new SQLiteAdaptablePlanDb(sqlitePath);
        await target.EnsureCreatedAsync(ct);
        await target.ClearAsync(ct);
        foreach (var t in templates)
            await target.TaskTemplates.InsertAsync(t, ct);
        foreach (var e in entries)
            await target.ScheduleEntries.InsertAsync(e, ct);
        foreach (var p in pages)
            await target.CustomPages.InsertAsync(p, ct);
        foreach (var o in dayOffsets)
            await target.DayOffsets.InsertAsync(o, ct);
        foreach (var u in users)
            await target.Users.InsertAsync(u, ct);

        File.WriteAllText(stampPath, today);
    }

    // Загрузка из локальной SQLite-копии — fallback, когда сервер БД недоступен.
    // Отдаёт данные владельца и старые записи без владельца (OwnerId == Guid.Empty);
    // CustomPage видна ещё и если ею поделились с пользователем.
    // null = файла нет или в нём нет данных.
    public static async Task<(List<TaskTemplate> Templates, List<ScheduleEntry> Entries, List<CustomPage> Pages, List<DayOffset> DayOffsets)?> LoadFromSqliteAsync(
        string sqlitePath, Guid ownerId, CancellationToken ct = default)
    {
        if (!File.Exists(sqlitePath))
            return null;

        using var db = new SQLiteAdaptablePlanDb(sqlitePath);
        await db.EnsureCreatedAsync(ct);
        var templates = (await db.TaskTemplates.GetAllAsync(ct)).Where(e => IsOwned(e, ownerId)).ToList();
        var entries = (await db.ScheduleEntries.GetAllAsync(ct)).Where(e => IsOwned(e, ownerId)).ToList();
        var pages = (await db.CustomPages.GetAllAsync(ct))
            .Where(p => IsOwned(p, ownerId) || p.SharedWithUserIds.Contains(ownerId)).ToList();
        var dayOffsets = (await db.DayOffsets.GetAllAsync(ct)).Where(e => IsOwned(e, ownerId)).ToList();
        if (templates.Count == 0 && entries.Count == 0 && pages.Count == 0 && dayOffsets.Count == 0)
            return null;

        return (templates, entries, pages, dayOffsets);
    }

    private static bool IsOwned(IOwnedEntity entity, Guid ownerId)
        => entity.OwnerId == ownerId || entity.OwnerId == Guid.Empty;

    // Пользователи из локальной копии — для входа, когда сервер недоступен.
    public static async Task<List<User>> LoadUsersFromSqliteAsync(string sqlitePath, CancellationToken ct = default)
    {
        if (!File.Exists(sqlitePath))
            return new List<User>();

        using var db = new SQLiteAdaptablePlanDb(sqlitePath);
        await db.EnsureCreatedAsync(ct);
        return (await db.Users.GetAllAsync(ct)).ToList();
    }

    // Немедленная запись сдвига дня в локальную копию (INSERT OR REPLACE —
    // одна запись с фиксированным Id перезаписывается).
    public static async Task SaveDayOffsetAsync(string sqlitePath, DayOffset offset, CancellationToken ct = default)
    {
        using var db = new SQLiteAdaptablePlanDb(sqlitePath);
        await db.EnsureCreatedAsync(ct);
        await db.DayOffsets.InsertAsync(offset, ct);
    }

    // Дата последнего бэкапа из файла-маркера, для показа в баннере.
    public static string? ReadLastBackupDate(string sqlitePath)
    {
        var stampPath = sqlitePath + ".backup-stamp";
        return File.Exists(stampPath) ? File.ReadAllText(stampPath).Trim() : null;
    }
}
