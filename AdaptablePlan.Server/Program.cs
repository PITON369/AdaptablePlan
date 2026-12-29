using AdaptablePlan.Core.Api;
using AdaptablePlan.Core.Data;
using AdaptablePlan.Core.Models;
using AdaptablePlan.Core.Security;
using AdaptablePlan.Core.Settings;
using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text.Json;

var builder = WebApplication.CreateBuilder(args);
var config = builder.Configuration;

var mongo = new MongoDbSettings
{
    ConnectionString = config["MongoDb:ConnectionString"] ?? string.Empty,
    DatabaseName = config["MongoDb:DatabaseName"] ?? string.Empty,
};
var port = int.TryParse(config["Server:Port"], out var parsedPort) ? parsedPort : 8443;
var certPath = config["Server:CertPath"] ?? string.Empty;
var certPassword = config["Server:CertPassword"] ?? string.Empty;
var updateDir = config["Update:Directory"] ?? Path.Combine(AppContext.BaseDirectory, "client");
var minVersion = (config["Update:MinVersion"] ?? string.Empty).Trim();

builder.WebHost.ConfigureKestrel(kestrel =>
{
    kestrel.ListenAnyIP(port, listen =>
    {
        if (certPath.Length > 0)
            listen.UseHttps(certPath, certPassword);
    });
});

IAdaptablePlanDb db = new MongoAdaptablePlanDb(mongo);
var auth = new AuthService(db);
var tokens = new ConcurrentDictionary<string, Guid>();
var json = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };

var app = builder.Build();

// Запрет старых клиентов: при заданном Update:MinVersion все запросы к /api,
// кроме обновления, требуют заголовок X-Client-Version не ниже минимума.
if (minVersion.Length > 0)
{
    app.Use(async (ctx, next) =>
    {
        var path = ctx.Request.Path;
        if (path.StartsWithSegments("/api") && !path.StartsWithSegments("/api/version"))
        {
            var clientVersion = ctx.Request.Headers["X-Client-Version"].ToString();
            if (clientVersion.Length == 0 || UpdateService.IsNewer(minVersion, clientVersion))
            {
                ctx.Response.StatusCode = StatusCodes.Status426UpgradeRequired;
                await ctx.Response.WriteAsync("Client version is outdated, update the application.");
                return;
            }
        }
        await next();
    });
}

static string NewToken() => Convert.ToHexString(RandomNumberGenerator.GetBytes(32));

static User Sanitize(User user) => new()
{
    Id = user.Id,
    Login = user.Login,
    IsAdmin = user.IsAdmin,
    CreatedAt = user.CreatedAt,
};

async Task<User?> CurrentUser(HttpContext ctx)
{
    var header = ctx.Request.Headers.Authorization.ToString();
    if (!header.StartsWith("Bearer ", StringComparison.Ordinal))
        return null;
    if (!tokens.TryGetValue(header["Bearer ".Length..], out var userId))
        return null;
    return await db.Users.GetByIdAsync(userId);
}

UserScopedAdaptablePlanDb Scoped(Guid userId) => new(db, userId);

static object? ParseId(string col, string id)
    => col == "DayOffsets" ? id : Guid.TryParse(id, out var guid) ? guid : null;

app.MapGet("/api/auth/has-users", async () =>
{
    var users = await db.Users.GetAllAsync();
    return Results.Ok(new { HasUsers = users.Count > 0 });
});

app.MapGet("/api/version", IResult () =>
{
    var manifest = Path.Combine(updateDir, "manifest.json");
    return File.Exists(manifest)
        ? Results.Text(File.ReadAllText(manifest), "application/json")
        : Results.NotFound();
});

app.MapGet("/api/version/min", IResult () =>
    minVersion.Length == 0 ? Results.NotFound() : Results.Text(minVersion, "text/plain"));

app.MapGet("/api/version/download", IResult () =>
{
    var manifestPath = Path.Combine(updateDir, "manifest.json");
    if (!File.Exists(manifestPath))
        return Results.NotFound();
    var fileName = "AdaptablePlan.zip";
    try
    {
        using var doc = JsonDocument.Parse(File.ReadAllText(manifestPath));
        if (doc.RootElement.TryGetProperty("File", out var file)
            && file.ValueKind == JsonValueKind.String
            && !string.IsNullOrWhiteSpace(file.GetString()))
            fileName = file.GetString()!;
    }
    catch (JsonException)
    {
        return Results.NotFound();
    }
    var root = Path.GetFullPath(updateDir);
    var zip = Path.GetFullPath(Path.Combine(root, fileName));
    if (!zip.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.Ordinal) || !File.Exists(zip))
        return Results.NotFound();
    return Results.File(zip, "application/zip", "AdaptablePlan.zip");
});

app.MapPost("/api/auth/login", async (LoginRequest req) =>
{
    var user = await auth.AuthenticateAsync((req.Login ?? string.Empty).Trim(), req.Password ?? string.Empty);
    if (user == null)
        return Results.Unauthorized();
    var token = NewToken();
    tokens[token] = user.Id;
    return Results.Ok(new AuthResponse(token, Sanitize(user)));
});

app.MapGet("/api/auth/me", async (HttpContext ctx) =>
{
    var user = await CurrentUser(ctx);
    return user == null ? Results.Unauthorized() : Results.Ok(Sanitize(user));
});

app.MapGet("/api/users", async (HttpContext ctx) =>
{
    var user = await CurrentUser(ctx);
    if (user == null)
        return Results.Unauthorized();
    if (!user.IsAdmin)
        return Results.Ok(new List<User> { Sanitize(user) });
    var users = await db.Users.GetAllAsync();
    return Results.Ok(users.Select(Sanitize).ToList());
});

app.MapGet("/api/users/by-login/{login}", async (string login, HttpContext ctx) =>
{
    var caller = await CurrentUser(ctx);
    if (caller == null)
        return Results.Unauthorized();
    var users = await db.Users.GetAllAsync();
    var found = users.FirstOrDefault(u => string.Equals(u.Login, login, StringComparison.OrdinalIgnoreCase));
    return found == null ? Results.NotFound() : Results.Ok(Sanitize(found));
});

app.MapGet("/api/users/{id:guid}", async (Guid id, HttpContext ctx) =>
{
    var caller = await CurrentUser(ctx);
    if (caller == null)
        return Results.Unauthorized();
    var user = await db.Users.GetByIdAsync(id);
    return user == null ? Results.NotFound() : Results.Ok(Sanitize(user));
});

app.MapPost("/api/users", async (LoginRequest req, HttpContext ctx) =>
{
    var users = await db.Users.GetAllAsync();
    if (users.Count > 0)
    {
        var caller = await CurrentUser(ctx);
        if (caller == null)
            return Results.Unauthorized();
        if (!caller.IsAdmin)
            return Results.StatusCode(StatusCodes.Status403Forbidden);
    }
    var login = (req.Login ?? string.Empty).Trim();
    var password = req.Password ?? string.Empty;
    if (login.Length == 0 || password.Length == 0)
        return Results.BadRequest();
    try
    {
        var user = await auth.CreateUserAsync(login, password, false);
        return Results.Ok(Sanitize(user));
    }
    catch (InvalidOperationException)
    {
        return Results.Conflict();
    }
});

app.MapDelete("/api/users/{id:guid}", async (Guid id, HttpContext ctx) =>
{
    var caller = await CurrentUser(ctx);
    if (caller == null)
        return Results.Unauthorized();
    if (!caller.IsAdmin)
        return Results.StatusCode(StatusCodes.Status403Forbidden);
    if (caller.Id == id)
        return Results.BadRequest();
    await auth.DeleteAccountAsync(id);
    return Results.Ok();
});

app.MapDelete("/api/users/{id:guid}/data", async (Guid id, HttpContext ctx) =>
{
    var caller = await CurrentUser(ctx);
    if (caller == null)
        return Results.Unauthorized();
    if (!caller.IsAdmin)
        return Results.StatusCode(StatusCodes.Status403Forbidden);
    await auth.DeleteUserDataAsync(id);
    return Results.Ok();
});

app.MapGet("/api/data/{col}", async (string col, HttpContext ctx) =>
{
    var user = await CurrentUser(ctx);
    if (user == null)
        return Results.Unauthorized();
    var s = Scoped(user.Id);
    switch (col)
    {
        case "TaskTemplates": return Results.Ok(await s.TaskTemplates.GetAllAsync());
        case "ScheduleEntries": return Results.Ok(await s.ScheduleEntries.GetAllAsync());
        case "CustomPages": return Results.Ok(await s.CustomPages.GetAllAsync());
        case "DayOffsets": return Results.Ok(await s.DayOffsets.GetAllAsync());
        case "PlanPages": return Results.Ok(await s.PlanPages.GetAllAsync());
        default: return Results.NotFound();
    }
});

app.MapGet("/api/data/{col}/{id}", async (string col, string id, HttpContext ctx) =>
{
    var user = await CurrentUser(ctx);
    if (user == null)
        return Results.Unauthorized();
    var parsed = ParseId(col, id);
    if (parsed == null)
        return Results.NotFound();
    var s = Scoped(user.Id);
    switch (col)
    {
        case "TaskTemplates":
        {
            var e = await s.TaskTemplates.GetByIdAsync(parsed);
            return e == null ? Results.NotFound() : Results.Ok(e);
        }
        case "ScheduleEntries":
        {
            var e = await s.ScheduleEntries.GetByIdAsync(parsed);
            return e == null ? Results.NotFound() : Results.Ok(e);
        }
        case "CustomPages":
        {
            var e = await s.CustomPages.GetByIdAsync(parsed);
            return e == null ? Results.NotFound() : Results.Ok(e);
        }
        case "DayOffsets":
        {
            var e = await s.DayOffsets.GetByIdAsync(parsed);
            return e == null ? Results.NotFound() : Results.Ok(e);
        }
        case "PlanPages":
        {
            var e = await s.PlanPages.GetByIdAsync(parsed);
            return e == null ? Results.NotFound() : Results.Ok(e);
        }
        default: return Results.NotFound();
    }
});

app.MapPost("/api/data/{col}", async (string col, HttpContext ctx) =>
{
    var user = await CurrentUser(ctx);
    if (user == null)
        return Results.Unauthorized();
    var s = Scoped(user.Id);
    switch (col)
    {
        case "TaskTemplates":
        {
            var e = await ctx.Request.ReadFromJsonAsync<TaskTemplate>(json);
            if (e == null)
                return Results.BadRequest();
            await s.TaskTemplates.InsertAsync(e);
            return Results.Ok();
        }
        case "ScheduleEntries":
        {
            var e = await ctx.Request.ReadFromJsonAsync<ScheduleEntry>(json);
            if (e == null)
                return Results.BadRequest();
            await s.ScheduleEntries.InsertAsync(e);
            return Results.Ok();
        }
        case "CustomPages":
        {
            var e = await ctx.Request.ReadFromJsonAsync<CustomPage>(json);
            if (e == null)
                return Results.BadRequest();
            await s.CustomPages.InsertAsync(e);
            return Results.Ok();
        }
        case "DayOffsets":
        {
            var e = await ctx.Request.ReadFromJsonAsync<DayOffset>(json);
            if (e == null)
                return Results.BadRequest();
            await s.DayOffsets.InsertAsync(e);
            return Results.Ok();
        }
        case "PlanPages":
        {
            var e = await ctx.Request.ReadFromJsonAsync<PlanPage>(json);
            if (e == null)
                return Results.BadRequest();
            await s.PlanPages.InsertAsync(e);
            return Results.Ok();
        }
        default: return Results.NotFound();
    }
});

app.MapPut("/api/data/{col}/range", async (string col, HttpContext ctx) =>
{
    var user = await CurrentUser(ctx);
    if (user == null)
        return Results.Unauthorized();
    var s = Scoped(user.Id);
    switch (col)
    {
        case "TaskTemplates":
        {
            var list = await ctx.Request.ReadFromJsonAsync<List<TaskTemplate>>(json);
            if (list == null)
                return Results.BadRequest();
            var visible = (await s.TaskTemplates.GetAllAsync()).Select(x => x.Id).ToHashSet();
            if (list.Any(x => !visible.Contains(x.Id)))
                return Results.NotFound();
            await s.TaskTemplates.UpdateRangeAsync(list);
            return Results.Ok();
        }
        case "ScheduleEntries":
        {
            var list = await ctx.Request.ReadFromJsonAsync<List<ScheduleEntry>>(json);
            if (list == null)
                return Results.BadRequest();
            var visible = (await s.ScheduleEntries.GetAllAsync()).Select(x => x.Id).ToHashSet();
            if (list.Any(x => !visible.Contains(x.Id)))
                return Results.NotFound();
            await s.ScheduleEntries.UpdateRangeAsync(list);
            return Results.Ok();
        }
        case "CustomPages":
        {
            var list = await ctx.Request.ReadFromJsonAsync<List<CustomPage>>(json);
            if (list == null)
                return Results.BadRequest();
            var visible = (await s.CustomPages.GetAllAsync()).Select(x => x.Id).ToHashSet();
            if (list.Any(x => !visible.Contains(x.Id)))
                return Results.NotFound();
            await s.CustomPages.UpdateRangeAsync(list);
            return Results.Ok();
        }
        case "DayOffsets":
        {
            var list = await ctx.Request.ReadFromJsonAsync<List<DayOffset>>(json);
            if (list == null)
                return Results.BadRequest();
            var visible = (await s.DayOffsets.GetAllAsync()).Select(x => x.Id).ToHashSet();
            if (list.Any(x => !visible.Contains(x.Id)))
                return Results.NotFound();
            await s.DayOffsets.UpdateRangeAsync(list);
            return Results.Ok();
        }
        case "PlanPages":
        {
            var list = await ctx.Request.ReadFromJsonAsync<List<PlanPage>>(json);
            if (list == null)
                return Results.BadRequest();
            var visible = (await s.PlanPages.GetAllAsync()).Select(x => x.Id).ToHashSet();
            if (list.Any(x => !visible.Contains(x.Id)))
                return Results.NotFound();
            await s.PlanPages.UpdateRangeAsync(list);
            return Results.Ok();
        }
        default: return Results.NotFound();
    }
});

app.MapPut("/api/data/{col}/{id}", async (string col, string id, HttpContext ctx) =>
{
    var user = await CurrentUser(ctx);
    if (user == null)
        return Results.Unauthorized();
    var parsed = ParseId(col, id);
    if (parsed == null)
        return Results.NotFound();
    var s = Scoped(user.Id);
    switch (col)
    {
        case "TaskTemplates":
        {
            var e = await ctx.Request.ReadFromJsonAsync<TaskTemplate>(json);
            if (e == null)
                return Results.BadRequest();
            if (await s.TaskTemplates.GetByIdAsync(parsed) == null)
                return Results.NotFound();
            await s.TaskTemplates.UpdateAsync(e);
            return Results.Ok();
        }
        case "ScheduleEntries":
        {
            var e = await ctx.Request.ReadFromJsonAsync<ScheduleEntry>(json);
            if (e == null)
                return Results.BadRequest();
            if (await s.ScheduleEntries.GetByIdAsync(parsed) == null)
                return Results.NotFound();
            await s.ScheduleEntries.UpdateAsync(e);
            return Results.Ok();
        }
        case "CustomPages":
        {
            var e = await ctx.Request.ReadFromJsonAsync<CustomPage>(json);
            if (e == null)
                return Results.BadRequest();
            if (await s.CustomPages.GetByIdAsync(parsed) == null)
                return Results.NotFound();
            await s.CustomPages.UpdateAsync(e);
            return Results.Ok();
        }
        case "DayOffsets":
        {
            var e = await ctx.Request.ReadFromJsonAsync<DayOffset>(json);
            if (e == null)
                return Results.BadRequest();
            if (await s.DayOffsets.GetByIdAsync(parsed) == null)
                return Results.NotFound();
            await s.DayOffsets.UpdateAsync(e);
            return Results.Ok();
        }
        case "PlanPages":
        {
            var e = await ctx.Request.ReadFromJsonAsync<PlanPage>(json);
            if (e == null)
                return Results.BadRequest();
            if (await s.PlanPages.GetByIdAsync(parsed) == null)
                return Results.NotFound();
            await s.PlanPages.UpdateAsync(e);
            return Results.Ok();
        }
        default: return Results.NotFound();
    }
});

app.MapDelete("/api/data/{col}/{id}", async (string col, string id, HttpContext ctx) =>
{
    var user = await CurrentUser(ctx);
    if (user == null)
        return Results.Unauthorized();
    var parsed = ParseId(col, id);
    if (parsed == null)
        return Results.NotFound();
    var s = Scoped(user.Id);
    switch (col)
    {
        case "TaskTemplates":
            if (await s.TaskTemplates.GetByIdAsync(parsed) == null)
                return Results.NotFound();
            await s.TaskTemplates.DeleteAsync(parsed);
            return Results.Ok();
        case "ScheduleEntries":
            if (await s.ScheduleEntries.GetByIdAsync(parsed) == null)
                return Results.NotFound();
            await s.ScheduleEntries.DeleteAsync(parsed);
            return Results.Ok();
        case "CustomPages":
            if (await s.CustomPages.GetByIdAsync(parsed) == null)
                return Results.NotFound();
            await s.CustomPages.DeleteAsync(parsed);
            return Results.Ok();
        case "DayOffsets":
            if (await s.DayOffsets.GetByIdAsync(parsed) == null)
                return Results.NotFound();
            await s.DayOffsets.DeleteAsync(parsed);
            return Results.Ok();
        case "PlanPages":
            if (await s.PlanPages.GetByIdAsync(parsed) == null)
                return Results.NotFound();
            await s.PlanPages.DeleteAsync(parsed);
            return Results.Ok();
        default: return Results.NotFound();
    }
});

app.MapPost("/api/data/clear", async (HttpContext ctx) =>
{
    var user = await CurrentUser(ctx);
    if (user == null)
        return Results.Unauthorized();
    await Scoped(user.Id).ClearAsync();
    return Results.Ok();
});

app.Run();

record LoginRequest(string? Login, string? Password);
record AuthResponse(string Token, User User);
