using ArkaPro.Site.Application.Interfaces;
using ArkaPro.Site.Application.Services;
using ArkaPro.Site.Infrastructure.Caching;
using ArkaPro.Site.Infrastructure.Manager;
using ArkaPro.Site.Infrastructure.Settings;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace ArkaPro.Site.Infrastructure;

public static class DependencyInjection
{
    /// <summary>Sem banco: manager (rede interna) + Redis.</summary>
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        // Origem dos dados: arkapro-manager-api
        services.Configure<ManagerSettings>(configuration.GetSection("Manager"));
        var manager = configuration.GetSection("Manager").Get<ManagerSettings>() ?? new ManagerSettings();
        if (string.IsNullOrWhiteSpace(manager.BaseUrl) || string.IsNullOrWhiteSpace(manager.ApiKey))
            throw new InvalidOperationException("Manager não configurado (variáveis Manager__BaseUrl e Manager__ApiKey).");

        services.AddHttpClient<IManagerContent, ManagerContentClient>(http =>
        {
            http.BaseAddress = new Uri(manager.BaseUrl.TrimEnd('/') + "/");
            http.Timeout = TimeSpan.FromSeconds(10);
        });

        services.Configure<ContentCacheSettings>(configuration.GetSection("Cache"));

        // Cache distribuído (Redis); sem connection string, direto à origem
        services.Configure<RedisSettings>(configuration.GetSection("Redis"));
        var redis = configuration.GetSection("Redis").Get<RedisSettings>() ?? new RedisSettings();
        if (!string.IsNullOrWhiteSpace(redis.ConnectionString))
            services.AddSingleton<RedisCacheStore>();
        else
            services.AddSingleton<NoOpCacheStore>();
        services.AddSingleton<ICacheStore>(sp => (ICacheStore?)sp.GetService<RedisCacheStore>() ?? sp.GetRequiredService<NoOpCacheStore>());
        services.AddSingleton<ICacheStatus>(sp => (ICacheStatus)sp.GetRequiredService<ICacheStore>());

        return services;
    }
}
