using AdaptablePlan.Core.Data;
using AdaptablePlan.Core.Models;
using System;
using System.Collections.Generic;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;

namespace AdaptablePlan.Core.Api;

// IAdaptablePlanDb поверх HTTP-API: сервер сам фильтрует данные по токену
// пользователя (тот же UserScopedAdaptablePlanDb), клиент ничего не решает.
public sealed class HttpAdaptablePlanDb : IAdaptablePlanDb
{
    private readonly ApiClient _client;

    public HttpAdaptablePlanDb(ApiClient client)
    {
        _client = client;
        TaskTemplates = new HttpRepository<TaskTemplate>(client, "TaskTemplates");
        ScheduleEntries = new HttpRepository<ScheduleEntry>(client, "ScheduleEntries");
        CustomPages = new HttpRepository<CustomPage>(client, "CustomPages");
        DayOffsets = new HttpRepository<DayOffset>(client, "DayOffsets");
        PlanPages = new HttpRepository<PlanPage>(client, "PlanPages");
        Users = new HttpUsersRepository(client);
    }

    public IRepository<TaskTemplate> TaskTemplates { get; }
    public IRepository<ScheduleEntry> ScheduleEntries { get; }
    public IRepository<CustomPage> CustomPages { get; }
    public IRepository<DayOffset> DayOffsets { get; }
    public IRepository<PlanPage> PlanPages { get; }
    public IRepository<User> Users { get; }

    public Task EnsureCreatedAsync(CancellationToken ct = default) => Task.CompletedTask;

    public Task ClearAsync(CancellationToken ct = default)
    {
        _client.Clear();
        return Task.CompletedTask;
    }
}

internal sealed class HttpRepository<T> : IRepository<T> where T : notnull
{
    private readonly ApiClient _client;
    private readonly string _collection;
    private readonly PropertyInfo? _idProperty = typeof(T).GetProperty("Id");

    public HttpRepository(ApiClient client, string collection)
    {
        _client = client;
        _collection = collection;
    }

    public Task<IReadOnlyList<T>> GetAllAsync(CancellationToken ct = default)
        => Task.FromResult<IReadOnlyList<T>>(_client.GetAll<T>(_collection));

    public Task<T?> GetByIdAsync(object id, CancellationToken ct = default)
        => Task.FromResult(_client.GetById<T>(_collection, id));

    public Task InsertAsync(T entity, CancellationToken ct = default)
    {
        _client.Insert(_collection, entity);
        return Task.CompletedTask;
    }

    public Task UpdateAsync(T entity, CancellationToken ct = default)
    {
        var id = _idProperty?.GetValue(entity)
            ?? throw new InvalidOperationException($"Type {typeof(T).Name} has no Id value.");
        _client.Update(_collection, id, entity);
        return Task.CompletedTask;
    }

    public Task UpdateRangeAsync(IEnumerable<T> entities, CancellationToken ct = default)
    {
        _client.UpdateRange(_collection, entities);
        return Task.CompletedTask;
    }

    public Task DeleteAsync(object id, CancellationToken ct = default)
    {
        _client.Delete(_collection, id);
        return Task.CompletedTask;
    }
}

internal sealed class HttpUsersRepository : IRepository<User>
{
    private readonly ApiClient _client;

    public HttpUsersRepository(ApiClient client)
    {
        _client = client;
    }

    public Task<IReadOnlyList<User>> GetAllAsync(CancellationToken ct = default)
        => Task.FromResult<IReadOnlyList<User>>(_client.GetUsers());

    public Task<User?> GetByIdAsync(object id, CancellationToken ct = default)
        => Task.FromResult(id is Guid guid ? _client.GetUserById(guid) : null);

    public Task InsertAsync(User entity, CancellationToken ct = default)
        => throw new NotSupportedException("Users are managed through auth endpoints.");

    public Task UpdateAsync(User entity, CancellationToken ct = default)
        => throw new NotSupportedException("Users are managed through auth endpoints.");

    public Task UpdateRangeAsync(IEnumerable<User> entities, CancellationToken ct = default)
        => throw new NotSupportedException("Users are managed through auth endpoints.");

    public Task DeleteAsync(object id, CancellationToken ct = default)
        => throw new NotSupportedException("Users are managed through auth endpoints.");
}
