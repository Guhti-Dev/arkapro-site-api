namespace ArkaPro.Site.Infrastructure.Settings;

/// <summary>De onde vem o conteúdo: arkapro-manager-api pela rede interna do Docker.</summary>
public class ManagerSettings
{
    /// <summary>Na VPS: http://arkapro-manager-api:8080.</summary>
    public string BaseUrl { get; set; } = string.Empty;

    /// <summary>= Internal__ApiKey do manager.</summary>
    public string ApiKey { get; set; } = string.Empty;
}

/// <summary>Cache distribuído (o Redis do arkapro-api, com prefixo próprio). Vazio = sem cache.</summary>
public class RedisSettings
{
    public string? ConnectionString { get; set; }
    public string KeyPrefix { get; set; } = "arka:site";
}
