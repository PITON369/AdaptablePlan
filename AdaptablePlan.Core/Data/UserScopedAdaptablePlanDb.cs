using AdaptablePlan.Core.Models;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace AdaptablePlan.Core.Data;

// Обёртка над базой, показывающая только данные пользователя.
// CustomPage дополнительно видна, если пользователь указан в SharedWithUserIds.
public sealed class UserScopedAdaptablePlanDb : IAdaptablePlanDb
{
    private readonly IAdaptablePlanDb _inner;
    private readonly Guid _userId;

    public UserScopedAdaptablePlanDb(IAdaptablePlanDb inner, Guid userId)
    {
        _inner = inner;
        _userId = userId;
        TaskTemplates = new UserScopedRepository<TaskTemplate>(inner.TaskTemplates, userId, Owned);
        ScheduleEntries = new UserScopedRepository<ScheduleEntry>(inner.ScheduleEntries, userId, Owned);
        CustomPages = new UserScopedRepository<CustomPage>(inner.CustomPages, userId, VisiblePage);
        DayOffsets = new UserScopedRepository<DayOffset>(inner.DayOffsets, userId, Owned);
        PlanPages = new UserScopedRepository<PlanPage>(inner.PlanPages, userId, Owned);
    }

    private static bool Owned(IOwnedEntity e, Guid userId) => e.OwnerId == userId;

    private static bool VisiblePage(IOwnedEntity e, Guid userId)
        => e.OwnerId == userId || (e is CustomPage p && p.SharedWithUserIds.Contains(userId));

    public IRepository<TaskTemplate> TaskTemplates { get; }
    public IRepository<ScheduleEntry> ScheduleEntries { get; }
    public IRepository<CustomPage> CustomPages { get; }
    public IRepository<DayOffset> DayOffsets { get; }
    public IRepository<PlanPage> PlanPages { get; }

    // Пользователи общие: нужны админу для управления и всем для выбора при шаринге.
    public IRepository<User> Users => _inner.Users;

    public Task EnsureCreatedAsync(CancellationToken ct = default) => _inner.EnsureCreatedAsync(ct);

    // Снос "БД пользователя": удаляются только его сущности, чужие страницы
    // не трогаем - лишь убираем пользователя из их списков расшарки.
    public async Task ClearAsync(CancellationToken ct = default)
    {
        foreach (var t in (await TaskTemplates.GetAllAsync(ct)).ToList())
            await _inner.TaskTemplates.DeleteAsync(t.Id, ct);
        foreach (var e in (await ScheduleEntries.GetAllAsync(ct)).ToList())
            await _inner.ScheduleEntries.DeleteAsync(e.Id, ct);
        foreach (var o in (await DayOffsets.GetAllAsync(ct)).ToList())
            await _inner.DayOffsets.DeleteAsync(o.Id, ct);
        foreach (var p in (await PlanPages.GetAllAsync(ct)).ToList())
            await _inner.PlanPages.DeleteAsync(p.Id, ct);
        foreach (var p in await _inner.CustomPages.GetAllAsync(ct))
        {
            if (p.OwnerId == _userId)
                await _inner.CustomPages.DeleteAsync(p.Id, ct);
            else if (p.SharedWithUserIds.Remove(_userId))
                await _inner.CustomPages.UpdateAsync(p, ct);
        }
    }
}

internal sealed class UserScopedRepository<T> : IRepository<T> where T : notnull
{
    private readonly IRepository<T> _inner;
    private readonly Guid _userId;
    private readonly Func<T, Guid, bool> _canSee;

    public UserScopedRepository(IRepository<T> inner, Guid userId, Func<T, Guid, bool> canSee)
    {
        _inner = inner;
        _userId = userId;
        _canSee = canSee;
    }

    public async Task<IReadOnlyList<T>> GetAllAsync(CancellationToken ct = default)
        => (await _inner.GetAllAsync(ct)).Where(e => _canSee(e, _userId)).ToList();

    public async Task<T?> GetByIdAsync(object id, CancellationToken ct = default)
    {
        var entity = await _inner.GetByIdAsync(id, ct);
        return entity is not null && _canSee(entity, _userId) ? entity : default;
    }

    public Task InsertAsync(T entity, CancellationToken ct = default)
    {
        if (entity is IOwnedEntity owned)
            owned.OwnerId = _userId;
        return _inner.InsertAsync(entity, ct);
    }

    public Task UpdateAsync(T entity, CancellationToken ct = default)
        => _inner.UpdateAsync(entity, ct);

    public Task UpdateRangeAsync(IEnumerable<T> entities, CancellationToken ct = default)
        => _inner.UpdateRangeAsync(entities, ct);

    public Task DeleteAsync(object id, CancellationToken ct = default)
        => _inner.DeleteAsync(id, ct);
}
