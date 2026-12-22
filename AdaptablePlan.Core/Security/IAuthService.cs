using AdaptablePlan.Core.Models;
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace AdaptablePlan.Core.Security;

// Вход и управление учётками. Реализации: локальная (AuthService поверх
// IAdaptablePlanDb) и клиентская к HTTP-API (ApiAuthService).
public interface IAuthService
{
    Task<IReadOnlyList<User>> GetUsersAsync(CancellationToken ct = default);
    Task<User?> AuthenticateAsync(string login, string password, CancellationToken ct = default);
    Task<User?> FindUserByLoginAsync(string login, CancellationToken ct = default);
    Task<User> CreateUserAsync(string login, string password, bool isAdmin, CancellationToken ct = default);
    Task DeleteAccountAsync(Guid userId, CancellationToken ct = default);
    Task DeleteUserDataAsync(Guid userId, CancellationToken ct = default);
}
