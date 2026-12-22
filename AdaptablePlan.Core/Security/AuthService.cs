using AdaptablePlan.Core.Data;
using AdaptablePlan.Core.Models;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace AdaptablePlan.Core.Security;

public sealed class AuthService : IAuthService
{
    private readonly IAdaptablePlanDb _db;

    public AuthService(IAdaptablePlanDb db)
    {
        _db = db;
    }

    public async Task<IReadOnlyList<User>> GetUsersAsync(CancellationToken ct = default)
        => await _db.Users.GetAllAsync(ct);

    public async Task<User?> AuthenticateAsync(string login, string password, CancellationToken ct = default)
    {
        var users = await _db.Users.GetAllAsync(ct);
        var user = users.FirstOrDefault(u => string.Equals(u.Login, login, StringComparison.OrdinalIgnoreCase));
        return user is not null && PasswordHasher.Verify(password, user.PasswordHash) ? user : null;
    }

    public async Task<User?> FindUserByLoginAsync(string login, CancellationToken ct = default)
    {
        var users = await _db.Users.GetAllAsync(ct);
        return users.FirstOrDefault(u => string.Equals(u.Login, login, StringComparison.OrdinalIgnoreCase));
    }

    // Первый созданный пользователь становится админом, и ему отходят данные
    // старой базы без владельца (OwnerId == Guid.Empty).
    public async Task<User> CreateUserAsync(string login, string password, bool isAdmin, CancellationToken ct = default)
    {
        var users = await _db.Users.GetAllAsync(ct);
        if (users.Any(u => string.Equals(u.Login, login, StringComparison.OrdinalIgnoreCase)))
            throw new InvalidOperationException($"Login already exists: {login}");

        var user = new User
        {
            Id = Guid.NewGuid(),
            Login = login,
            PasswordHash = PasswordHasher.Hash(password),
            IsAdmin = isAdmin || users.Count == 0,
            CreatedAt = DateTime.UtcNow,
        };
        await _db.Users.InsertAsync(user, ct);

        if (users.Count == 0)
            await AdoptLegacyDataAsync(user.Id, ct);

        return user;
    }

    public async Task DeleteAccountAsync(Guid userId, CancellationToken ct = default)
    {
        var pages = await _db.CustomPages.GetAllAsync(ct);
        var changed = new List<CustomPage>();
        foreach (var page in pages)
            if (page.SharedWithUserIds.Remove(userId))
                changed.Add(page);
        if (changed.Count > 0)
            await _db.CustomPages.UpdateRangeAsync(changed, ct);

        await _db.Users.DeleteAsync(userId, ct);
    }

    public async Task DeleteUserDataAsync(Guid userId, CancellationToken ct = default)
    {
        var templates = (await _db.TaskTemplates.GetAllAsync(ct)).Where(e => e.OwnerId == userId).ToList();
        foreach (var t in templates)
            await _db.TaskTemplates.DeleteAsync(t.Id, ct);

        var entries = (await _db.ScheduleEntries.GetAllAsync(ct)).Where(e => e.OwnerId == userId).ToList();
        foreach (var e in entries)
            await _db.ScheduleEntries.DeleteAsync(e.Id, ct);

        var pages = (await _db.CustomPages.GetAllAsync(ct)).Where(e => e.OwnerId == userId).ToList();
        foreach (var p in pages)
            await _db.CustomPages.DeleteAsync(p.Id, ct);

        var dayOffsets = (await _db.DayOffsets.GetAllAsync(ct)).Where(e => e.OwnerId == userId).ToList();
        foreach (var d in dayOffsets)
            await _db.DayOffsets.DeleteAsync(d.Id, ct);

        var planPages = (await _db.PlanPages.GetAllAsync(ct)).Where(e => e.OwnerId == userId).ToList();
        foreach (var p in planPages)
            await _db.PlanPages.DeleteAsync(p.Id, ct);
    }

    private async Task AdoptLegacyDataAsync(Guid ownerId, CancellationToken ct)
    {
        var templates = (await _db.TaskTemplates.GetAllAsync(ct)).Where(e => e.OwnerId == Guid.Empty).ToList();
        foreach (var t in templates)
            t.OwnerId = ownerId;
        if (templates.Count > 0)
            await _db.TaskTemplates.UpdateRangeAsync(templates, ct);

        var entries = (await _db.ScheduleEntries.GetAllAsync(ct)).Where(e => e.OwnerId == Guid.Empty).ToList();
        foreach (var e in entries)
            e.OwnerId = ownerId;
        if (entries.Count > 0)
            await _db.ScheduleEntries.UpdateRangeAsync(entries, ct);

        var pages = (await _db.CustomPages.GetAllAsync(ct)).Where(e => e.OwnerId == Guid.Empty).ToList();
        foreach (var p in pages)
            p.OwnerId = ownerId;
        if (pages.Count > 0)
            await _db.CustomPages.UpdateRangeAsync(pages, ct);

        var planPages = (await _db.PlanPages.GetAllAsync(ct)).Where(e => e.OwnerId == Guid.Empty).ToList();
        foreach (var p in planPages)
            p.OwnerId = ownerId;
        if (planPages.Count > 0)
            await _db.PlanPages.UpdateRangeAsync(planPages, ct);

        // У DayOffset фиксированный Id, поэтому старую запись переносим под
        // новый Id с идентификатором владельца.
        var dayOffsets = (await _db.DayOffsets.GetAllAsync(ct)).Where(e => e.OwnerId == Guid.Empty).ToList();
        foreach (var offset in dayOffsets)
        {
            offset.OwnerId = ownerId;
            if (offset.Id == "day-offset")
            {
                await _db.DayOffsets.DeleteAsync(offset.Id, ct);
                offset.Id = $"day-offset:{ownerId}";
                await _db.DayOffsets.InsertAsync(offset, ct);
            }
            else
            {
                await _db.DayOffsets.UpdateAsync(offset, ct);
            }
        }
    }
}
