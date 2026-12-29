using AdaptablePlan.Core.Models;
using AdaptablePlan.Core.Settings;
using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading;

namespace AdaptablePlan.Core.Api;

// Клиент HTTP-API сервера (AdaptablePlan.Server). Запросы синхронные
// (HttpClient.Send) по той же причине, что и в MongoRepository: вызовы с
// UI-потока через GetAwaiter().GetResult() не создают дедлок.
public sealed class ApiClient
{
    private static readonly JsonSerializerOptions Json = new() { PropertyNameCaseInsensitive = true };

    private readonly HttpClient _http;

    public ApiClient(ApiSettings settings)
    {
        var handler = new HttpClientHandler();
        var thumbprint = settings.CertThumbprint.Replace(" ", "").ToUpperInvariant();
        if (thumbprint.Length > 0)
            handler.ServerCertificateCustomValidationCallback = (_, cert, _, _) =>
                cert != null && string.Equals(cert.Thumbprint, thumbprint, StringComparison.OrdinalIgnoreCase);
        _http = new HttpClient(handler)
        {
            BaseAddress = new Uri(settings.BaseUrl.TrimEnd('/') + "/"),
            Timeout = TimeSpan.FromSeconds(15),
        };
        _http.DefaultRequestHeaders.Add("X-Client-Version", UpdateService.CurrentVersion);
    }

    public string Token { get; set; } = string.Empty;

    public User? CurrentUser { get; set; }

    private sealed class AuthResponse
    {
        public string Token { get; set; } = string.Empty;
        public User User { get; set; } = new();
    }

    private sealed class HasUsersResponse
    {
        public bool HasUsers { get; set; }
    }

    private HttpResponseMessage Send(HttpMethod method, string path, object? body = null)
    {
        var request = new HttpRequestMessage(method, path);
        if (Token.Length > 0)
            request.Headers.Add("Authorization", "Bearer " + Token);
        if (body != null)
            request.Content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json");
        return _http.Send(request);
    }

    private static T? Read<T>(HttpResponseMessage response)
    {
        try
        {
            using var stream = response.Content.ReadAsStream();
            return JsonSerializer.Deserialize<T>(stream, Json);
        }
        catch (JsonException)
        {
            return default;
        }
    }

    public bool HasUsers()
    {
        using var r = Send(HttpMethod.Get, "api/auth/has-users");
        r.EnsureSuccessStatusCode();
        return Read<HasUsersResponse>(r)?.HasUsers == true;
    }

    public User? Authenticate(string login, string password)
    {
        using var r = Send(HttpMethod.Post, "api/auth/login", new { Login = login, Password = password });
        if (r.StatusCode == HttpStatusCode.Unauthorized)
            return null;
        r.EnsureSuccessStatusCode();
        var auth = Read<AuthResponse>(r);
        if (auth == null)
            return null;
        Token = auth.Token;
        CurrentUser = auth.User;
        return auth.User;
    }

    public User? GetMe()
    {
        using var r = Send(HttpMethod.Get, "api/auth/me");
        if (r.StatusCode == HttpStatusCode.Unauthorized)
            return null;
        r.EnsureSuccessStatusCode();
        var user = Read<User>(r);
        CurrentUser = user;
        return user;
    }

    public List<User> GetUsers()
    {
        using var r = Send(HttpMethod.Get, "api/users");
        r.EnsureSuccessStatusCode();
        return Read<List<User>>(r) ?? new();
    }

    public User? GetUserById(Guid id)
    {
        using var r = Send(HttpMethod.Get, $"api/users/{id}");
        if (r.StatusCode == HttpStatusCode.NotFound)
            return null;
        r.EnsureSuccessStatusCode();
        return Read<User>(r);
    }

    public User? FindUserByLogin(string login)
    {
        using var r = Send(HttpMethod.Get, "api/users/by-login/" + Uri.EscapeDataString(login));
        if (r.StatusCode == HttpStatusCode.NotFound)
            return null;
        r.EnsureSuccessStatusCode();
        return Read<User>(r);
    }

    public User CreateUser(string login, string password)
    {
        using var r = Send(HttpMethod.Post, "api/users", new { Login = login, Password = password });
        if (r.StatusCode is HttpStatusCode.Conflict or HttpStatusCode.Forbidden or HttpStatusCode.BadRequest)
            throw new InvalidOperationException($"Cannot create user: {login}");
        r.EnsureSuccessStatusCode();
        return Read<User>(r) ?? throw new InvalidOperationException("Empty user response.");
    }

    public void DeleteAccount(Guid id)
    {
        using var r = Send(HttpMethod.Delete, $"api/users/{id}");
        r.EnsureSuccessStatusCode();
    }

    public void DeleteUserData(Guid id)
    {
        using var r = Send(HttpMethod.Delete, $"api/users/{id}/data");
        r.EnsureSuccessStatusCode();
    }

    public List<T> GetAll<T>(string collection)
    {
        using var r = Send(HttpMethod.Get, "api/data/" + collection);
        r.EnsureSuccessStatusCode();
        return Read<List<T>>(r) ?? new();
    }

    public T? GetById<T>(string collection, object id)
    {
        using var r = Send(HttpMethod.Get, $"api/data/{collection}/{Uri.EscapeDataString(id.ToString() ?? string.Empty)}");
        if (r.StatusCode == HttpStatusCode.NotFound)
            return default;
        r.EnsureSuccessStatusCode();
        return Read<T>(r);
    }

    public void Insert<T>(string collection, T entity)
    {
        using var r = Send(HttpMethod.Post, "api/data/" + collection, entity);
        r.EnsureSuccessStatusCode();
    }

    public void Update<T>(string collection, object id, T entity)
    {
        using var r = Send(HttpMethod.Put, $"api/data/{collection}/{Uri.EscapeDataString(id.ToString() ?? string.Empty)}", entity);
        r.EnsureSuccessStatusCode();
    }

    public void UpdateRange<T>(string collection, IEnumerable<T> entities)
    {
        using var r = Send(HttpMethod.Put, $"api/data/{collection}/range", entities);
        r.EnsureSuccessStatusCode();
    }

    public void Delete(string collection, object id)
    {
        using var r = Send(HttpMethod.Delete, $"api/data/{collection}/{Uri.EscapeDataString(id.ToString() ?? string.Empty)}");
        r.EnsureSuccessStatusCode();
    }

    public void Clear()
    {
        using var r = Send(HttpMethod.Post, "api/data/clear");
        r.EnsureSuccessStatusCode();
    }

    public UpdateManifest? GetUpdateManifest()
    {
        using var r = Send(HttpMethod.Get, "api/version");
        if (r.StatusCode == HttpStatusCode.NotFound)
            return null;
        r.EnsureSuccessStatusCode();
        return Read<UpdateManifest>(r);
    }

    public string? GetMinVersion()
    {
        using var r = Send(HttpMethod.Get, "api/version/min");
        if (r.StatusCode == HttpStatusCode.NotFound)
            return null;
        r.EnsureSuccessStatusCode();
        var text = r.Content.ReadAsStringAsync().GetAwaiter().GetResult().Trim();
        return text.Length == 0 ? null : text;
    }

    public void DownloadUpdate(string destinationPath)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "api/version/download");
        using var r = _http.Send(request, HttpCompletionOption.ResponseHeadersRead);
        r.EnsureSuccessStatusCode();
        using var stream = r.Content.ReadAsStream();
        using var file = System.IO.File.Create(destinationPath);
        stream.CopyTo(file);
    }
}
