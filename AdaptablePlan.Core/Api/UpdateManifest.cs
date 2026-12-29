namespace AdaptablePlan.Core.Api;

// Описание последней версии клиента на сервере: Version, Sha256, File и
// Rollback подписаны приватным ключом на машине разработки, Signature -
// Base64 RSA-подписи. File - путь zip относительно каталога client на сервере,
// Rollback=true разрешает откат на версию старше текущей.
public class UpdateManifest
{
    public string Version { get; set; } = string.Empty;
    public string Sha256 { get; set; } = string.Empty;
    public string File { get; set; } = string.Empty;
    public bool Rollback { get; set; }
    public string Signature { get; set; } = string.Empty;
}
