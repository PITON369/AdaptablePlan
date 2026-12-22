using AdaptablePlan.Core.Api;
using AdaptablePlan.Core.Data;
using AdaptablePlan.Core.Security;
using AdaptablePlan.Core.Settings;
using AdaptablePlan.UI;
using Avalonia;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using System;
using System.IO;

namespace AdaptablePlan.Desktop;

class Program
{
    public static IServiceProvider Services { get; private set; } = default!;

    /// <summary>
    /// Set to <c>DbType.MongoDb</c> to switch to MongoDB.
    /// Set to <c>DbType.Sqlite</c> to use local SQLite file.
    /// </summary>
    private const DbType DatabaseProvider = DbType.Sqlite;

    [STAThread]
    public static void Main(string[] args)
    {
        var services = new ServiceCollection();

        var configuration = new ConfigurationBuilder()
            .SetBasePath(AppContext.BaseDirectory)
            .AddJsonFile("appsettings.json", optional: true)
            .Build();

        // --- DB settings ---
        var dbType = Enum.TryParse<DbType>(configuration["DbType"], ignoreCase: true, out var parsed)
            ? parsed
            : DatabaseProvider;

        var mongoConnectionString = configuration["MongoDb:ConnectionString"] ?? string.Empty;
        var mongoDatabaseName = configuration["MongoDb:DatabaseName"] ?? string.Empty;

        var sqlitePath = configuration["Sqlite:DatabasePath"]
            ?? Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "AdaptablePlan",
                "adaptable_plan.db");

        var apiBaseUrl = configuration["Api:BaseUrl"] ?? string.Empty;
        var apiThumbprint = configuration["Api:CertThumbprint"] ?? string.Empty;

        services.AddSingleton(new MongoDbSettings
        {
            ConnectionString = mongoConnectionString,
            DatabaseName = mongoDatabaseName,
        });

        services.AddSingleton(new SqliteDbSettings { DatabasePath = sqlitePath });

        services.AddSingleton(new ApiSettings
        {
            BaseUrl = apiBaseUrl,
            CertThumbprint = apiThumbprint,
        });

        services.AddSingleton(typeof(DbType), dbType);

        if (dbType == DbType.Api)
        {
            services.AddSingleton<ApiClient>();
            services.AddSingleton<IAuthService, ApiAuthService>();
        }
        else
        {
            switch (dbType)
            {
                case DbType.MongoDb:
                    services.AddSingleton<IAdaptablePlanDb, MongoAdaptablePlanDb>();
                    break;

                case DbType.Sqlite:
                default:
                    services.AddSingleton<IAdaptablePlanDb>(sp => new SQLiteAdaptablePlanDb(sqlitePath));
                    break;
            }
            services.AddSingleton<IAuthService>(sp => new AuthService(sp.GetRequiredService<IAdaptablePlanDb>()));
        }

        // --- UI ---

        Services = services.BuildServiceProvider();

        Directory.CreateDirectory(Path.GetDirectoryName(sqlitePath)!);

        if (dbType != DbType.Api)
        {
            // Initialize DB (creates SQLite file/tables; no-op for MongoDB)
            var db = Services.GetRequiredService<IAdaptablePlanDb>();
            db.EnsureCreatedAsync().GetAwaiter().GetResult();

            // Daily backup of server data into local SQLite (skipped if already done today)
            if (dbType == DbType.MongoDb)
            {
                try
                {
                    SqliteBackup.BackupTodayAsync(db, sqlitePath).GetAwaiter().GetResult();
                }
                catch
                {
                    // сервер недоступен — бэкап пропускаем, приложение продолжает работать
                }
            }
        }

        // [TEST] Comment out to simulate "no DB" fallback
        ViewModelLocator.Initialize(Services);

        BuildAvaloniaApp()
            .StartWithClassicDesktopLifetime(args);
    }

    public static AppBuilder BuildAvaloniaApp()
        => AppBuilder.Configure<App>()
            .UsePlatformDetect()
#if DEBUG
            .WithDeveloperTools()
#endif
            .WithInterFont()
            .LogToTrace();
}
