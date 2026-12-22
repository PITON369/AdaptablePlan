using AdaptablePlan.Core.Api;
using AdaptablePlan.Core.Models;
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace AdaptablePlan.Core.Security;

public sealed class ApiAuthService : IAuthService
{
    private readonly ApiClient _client;

    public ApiAuthService(ApiClient client)
    {
        _client = client;
    }

    public Task<IReadOnlyList<User>> GetUsersAsync(CancellationToken ct = default)
        => Task.FromResult<IReadOnlyList<User>>(_client.GetUsers());

    public Task<User?> AuthenticateAsync(string login, string password, CancellationToken ct = default)
        => Task.FromResult(_client.Authenticate(login, password));

    public Task<User?> FindUserByLoginAsync(string login, CancellationToken ct = default)
        => Task.FromResult(_client.FindUserByLogin(login));

    public Task<User> CreateUserAsync(string login, string password, bool isAdmin, CancellationToken ct = default)
        => Task.FromResult(_client.CreateUser(login, password));

    public Task DeleteAccountAsync(Guid userId, CancellationToken ct = default)
    {
        _client.DeleteAccount(userId);
        return Task.CompletedTask;
    }

    public Task DeleteUserDataAsync(Guid userId, CancellationToken ct = default)
    {
        _client.DeleteUserData(userId);
        return Task.CompletedTask;
    }
}
