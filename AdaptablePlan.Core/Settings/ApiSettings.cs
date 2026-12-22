namespace AdaptablePlan.Core.Settings;

public class ApiSettings
{
    public string BaseUrl { get; init; } = string.Empty;

    // Отпечаток SHA-1 самоподписанного сертификата сервера; пусто - проверка
    // цепочки стандартная.
    public string CertThumbprint { get; init; } = string.Empty;
}
