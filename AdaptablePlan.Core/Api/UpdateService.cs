using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;

namespace AdaptablePlan.Core.Api;

// Обновление клиента через сервер: манифест с версией и sha256 подписан
// RSA-ключом на машине разработки (публичный ключ ниже), zip скачивается во
// временную папку, проверяется по sha256 и распаковывается; применение -
// через update.cmd, который ждёт выхода процесса и подменяет папку приложения.
public static class UpdateService
{
    private const string PublicKey =
        "MIIBIjANBgkqhkiG9w0BAQEFAAOCAQ8AMIIBCgKCAQEAt2pdUfQl913MP08yjMrLWv33y0ha3bKIM1sSDxVcZGZKVlaLXeczE+0k8qVL5FXh5j34/3ijOAqTDfPenWh7a8isaWU0/I4L040Np762JvVrDZi9ROUAGoKMhIeJRWWEHe+SvaEfk8hx0BGbaGdNOQ1L8p1ExpcS5LqNsddYb8iohFABe/6lebGhDwfg+T+R75/BSgHOJM9jNU7NhCi21P2KpkJifCvthhlJFWJYnBk+uNyzAZJ9X3q3APTuEz7tP839mO9trobEgI3hWxwrRfmGyuUYoLV5xRhd/RxYWPlNjO6FLrYzGjeJ7188ANth2u6T2cBNYygurD5kFdLxtwIDAQAB";

    private const string ExeName = "AdaptablePlan.Desktop.exe";

    public static string CurrentVersion { get; } = ReadCurrentVersion();

    private static string UpdatesDirectory
        => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "AdaptablePlan", "updates");

    private static string NewDirectory => Path.Combine(UpdatesDirectory, "new");

    private static string ReadCurrentVersion()
    {
        var exe = Assembly.GetEntryAssembly();
        var fileVersion = exe == null || string.IsNullOrEmpty(exe.Location)
            ? null
            : FileVersionInfo.GetVersionInfo(exe.Location).FileVersion;
        var version = fileVersion is null or "1.0.0.0"
            ? exe?.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
                ?.Split('+')[0]
            : fileVersion;
        return version ?? string.Empty;
    }

    public static UpdateManifest? FindUpdate(ApiClient api, string currentVersion)
    {
        var manifest = api.GetUpdateManifest();
        if (manifest == null || !IsSignatureValid(manifest))
            return null;
        if (manifest.Rollback)
            return manifest.Version != currentVersion ? manifest : null;
        return IsNewer(manifest.Version, currentVersion) ? manifest : null;
    }

    private static bool IsSignatureValid(UpdateManifest manifest)
    {
        try
        {
            using var rsa = RSA.Create();
            rsa.ImportSubjectPublicKeyInfo(Convert.FromBase64String(PublicKey), out _);
            var payload = Encoding.UTF8.GetBytes(manifest.Version + "\n" + manifest.Sha256
                + "\n" + manifest.File + "\n" + (manifest.Rollback ? "true" : "false"));
            return rsa.VerifyData(payload, Convert.FromBase64String(manifest.Signature),
                HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        }
        catch
        {
            return false;
        }
    }

    // Версии вида "2026.12.29.130" - сравниваются числово по сегментам.
    public static bool IsNewer(string candidate, string current)
    {
        var a = ParseVersion(candidate);
        var b = ParseVersion(current);
        if (a == null || b == null)
            return false;
        for (var i = 0; i < Math.Max(a.Length, b.Length); i++)
        {
            var x = i < a.Length ? a[i] : 0;
            var y = i < b.Length ? b[i] : 0;
            if (x != y)
                return x > y;
        }
        return false;
    }

    private static int[]? ParseVersion(string version)
    {
        var parts = version.Split('-')[0].Split('.');
        var result = new int[parts.Length];
        for (var i = 0; i < parts.Length; i++)
            if (!int.TryParse(parts[i], out result[i]))
                return null;
        return result;
    }

    public static void DownloadAndStage(ApiClient api, UpdateManifest manifest)
    {
        Directory.CreateDirectory(UpdatesDirectory);
        var zipPath = Path.Combine(UpdatesDirectory, "download.zip");
        api.DownloadUpdate(zipPath);
        using (var stream = File.OpenRead(zipPath))
        {
            var hash = Convert.ToHexString(SHA256.HashData(stream));
            if (!string.Equals(hash, manifest.Sha256, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Update hash mismatch.");
        }
        if (Directory.Exists(NewDirectory))
            Directory.Delete(NewDirectory, true);
        ZipFile.ExtractToDirectory(zipPath, NewDirectory);
        if (!File.Exists(Path.Combine(NewDirectory, ExeName)))
            throw new InvalidOperationException("Update archive has no executable.");
    }

    private static string AppDirectory
        => AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);

    private static string OldDirectory => AppDirectory + ".old";

    public static bool HasPreviousVersion => Directory.Exists(OldDirectory);

    // update.cmd ждёт выхода текущего процесса, подменяет папку приложения
    // и запускает новую версию; старая папка остаётся как app.old для отката.
    public static void LaunchUpdateAndExit()
    {
        var appDir = AppDirectory;
        var script = $"if exist \"{OldDirectory}\" rd /s /q \"{OldDirectory}\"\r\n"
            + $"move \"{appDir}\" \"{OldDirectory}\" >nul\r\n"
            + $"move \"{NewDirectory}\" \"{appDir}\" >nul\r\n";
        LaunchCmdAndExit(script, appDir);
    }

    // Локальный откат: на место приложения возвращается app.old, сбойная
    // версия удаляется.
    public static void LaunchRollbackAndExit()
    {
        var appDir = AppDirectory;
        var failedDir = appDir + ".failed";
        var script = $"if exist \"{failedDir}\" rd /s /q \"{failedDir}\"\r\n"
            + $"move \"{appDir}\" \"{failedDir}\" >nul\r\n"
            + $"move \"{OldDirectory}\" \"{appDir}\" >nul\r\n"
            + $"start \"\" \"{Path.Combine(appDir, ExeName)}\"\r\n"
            + $"rd /s /q \"{failedDir}\" >nul 2>nul\r\n";
        LaunchCmdAndExit(script, appDir, startExe: false);
    }

    // chcp 65001 - на случай не-ASCII путей.
    private static void LaunchCmdAndExit(string script, string appDir, bool startExe = true)
    {
        Directory.CreateDirectory(UpdatesDirectory);
        var cmdPath = Path.Combine(UpdatesDirectory, "update.cmd");
        var pid = Environment.ProcessId;
        var cmd = "@echo off\r\n"
            + "chcp 65001 >nul\r\n"
            + ":wait\r\n"
            + $"tasklist /FI \"PID eq {pid}\" | find \"{pid}\" >nul\r\n"
            + "if not errorlevel 1 (\r\n"
            + "  timeout /t 1 /nobreak >nul\r\n"
            + "  goto wait\r\n"
            + ")\r\n"
            + script
            + (startExe ? $"start \"\" \"{Path.Combine(appDir, ExeName)}\"\r\n" : string.Empty);
        File.WriteAllText(cmdPath, cmd, new UTF8Encoding(false));
        Process.Start(new ProcessStartInfo("cmd.exe", $"/c \"{cmdPath}\"")
        {
            CreateNoWindow = true,
            UseShellExecute = false,
            WorkingDirectory = UpdatesDirectory,
        });
    }
}
