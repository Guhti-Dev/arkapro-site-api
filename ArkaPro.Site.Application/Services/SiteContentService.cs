using ArkaPro.Site.Application.Contracts;
using ArkaPro.Site.Application.Interfaces;
using ArkaPro.Site.Domain.Exceptions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ArkaPro.Site.Application.Services;

/// <summary>Configuração do cache do conteúdo (seção "Cache").</summary>
public sealed class ContentCacheSettings
{
    /// <summary>Quanto tempo o conteúdo fica no Redis antes de perguntar de novo ao manager.</summary>
    public int Seconds { get; set; } = 60;
}

/// <summary>Última resposta boa do manager, em memória (sobrevive a Redis e manager fora ao mesmo tempo).</summary>
public sealed class LastGoodContent
{
    private SiteContent? _value;
    public SiteContent? Value => Volatile.Read(ref _value);
    public void Set(SiteContent value) => Volatile.Write(ref _value, value);
}

/// <summary>
/// Conteúdo do site, só leitura. Ordem de busca:
/// <list type="number">
/// <item>Redis (<c>content</c>, TTL curto) — a maioria das visitas para aqui;</item>
/// <item>arkapro-manager-api (que por sua vez tem cache próprio e só lê o banco depois de uma edição);</item>
/// <item>manager fora → última cópia boa (memória, depois Redis <c>content:last</c>, sem TTL);</item>
/// <item>nada disso → 503, e o site usa o conteúdo fixo dele.</item>
/// </list>
/// </summary>
public sealed class SiteContentService
{
    private const string Key     = "content";
    private const string LastKey = "content:last";

    private readonly ICacheStore _cache;
    private readonly IManagerContent _manager;
    private readonly LastGoodContent _lastGood;
    private readonly TimeSpan _ttl;
    private readonly ILogger<SiteContentService> _logger;

    public SiteContentService(ICacheStore cache, IManagerContent manager, LastGoodContent lastGood,
        IOptions<ContentCacheSettings> settings, ILogger<SiteContentService> logger)
    {
        _cache    = cache;
        _manager  = manager;
        _lastGood = lastGood;
        _ttl      = TimeSpan.FromSeconds(Math.Clamp(settings.Value.Seconds, 5, 3600));
        _logger   = logger;
    }

    public async Task<SiteContent> GetAsync(CancellationToken ct = default)
    {
        try
        {
            return await _cache.GetOrSetAsync(Key, LoadFromManagerAsync, _ttl, ct);
        }
        catch (ServiceUnavailableException ex)
        {
            var last = _lastGood.Value ?? await _cache.GetAsync<SiteContent>(LastKey, ct);
            if (last is null) throw;
            _logger.LogWarning(ex, "Manager indisponível; servindo a última cópia do conteúdo ({GeneratedAt:O}).", last.GeneratedAt);
            return last;
        }
    }

    /// <summary>
    /// Plano do link de divulgação (/plano/{código}). Mesma ordem do conteúdo: Redis <c>plan:{código}</c> →
    /// manager → última cópia <c>plan:{código}:last</c>. Código que não existe → <see cref="NotFoundException"/>.
    /// </summary>
    public async Task<SitePlanPage> GetPlanAsync(string code, CancellationToken ct = default)
    {
        var normalized = new string((code ?? string.Empty).Trim().TrimStart('#').ToUpperInvariant().Where(char.IsLetterOrDigit).ToArray());
        if (normalized.Length is 0 or > 40) throw new NotFoundException("Plano não encontrado.");

        SitePlanLookup lookup;
        try
        {
            lookup = await _cache.GetOrSetAsync($"plan:{normalized}", async c =>
            {
                var plan = await _manager.GetPlanAsync(normalized, c);
                if (plan is not null) await _cache.SetAsync($"plan:{normalized}:last", plan, ttl: null, c);
                return new SitePlanLookup(plan);
            }, _ttl, ct);
        }
        catch (ServiceUnavailableException ex)
        {
            var last = await _cache.GetAsync<SitePlanPage>($"plan:{normalized}:last", ct);
            if (last is null) throw;
            _logger.LogWarning(ex, "Manager indisponível; servindo a última cópia do plano {Code}.", normalized);
            return last;
        }
        return lookup.Plan ?? throw new NotFoundException("Plano não encontrado.");
    }

    private async Task<SiteContent> LoadFromManagerAsync(CancellationToken ct)
    {
        var content = await _manager.GetContentAsync(ct);
        _lastGood.Set(content);
        await _cache.SetAsync(LastKey, content, ttl: null, ct);
        return content;
    }
}
