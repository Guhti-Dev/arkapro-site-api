using ArkaPro.Site.Application.Contracts;

namespace ArkaPro.Site.Application.Interfaces;

/// <summary>Leitura do conteúdo no arkapro-manager-api (rota interna, X-Api-Key). Única origem dos dados.</summary>
public interface IManagerContent
{
    /// <exception cref="Domain.Exceptions.ServiceUnavailableException">Manager fora ou respondendo erro.</exception>
    Task<SiteContent> GetContentAsync(CancellationToken cancellationToken = default);
}

/// <summary>
/// Cache distribuído (Redis), fail-open: com erro ou sem Redis, a leitura vai direto à origem.
/// Mesmo padrão do manager e do arkapro-api.
/// </summary>
public interface ICacheStore
{
    Task<T> GetOrSetAsync<T>(string key, Func<CancellationToken, Task<T>> factory, TimeSpan ttl, CancellationToken cancellationToken = default);

    /// <summary>Lê uma chave (null se não houver ou se o Redis estiver fora).</summary>
    Task<T?> GetAsync<T>(string key, CancellationToken cancellationToken = default) where T : class;

    /// <summary>Grava uma chave; sem ttl, não expira.</summary>
    Task SetAsync<T>(string key, T value, TimeSpan? ttl = null, CancellationToken cancellationToken = default);
}
