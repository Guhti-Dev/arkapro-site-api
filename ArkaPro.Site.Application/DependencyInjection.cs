using ArkaPro.Site.Application.Services;
using Microsoft.Extensions.DependencyInjection;

namespace ArkaPro.Site.Application;

public static class DependencyInjection
{
    /// <summary>Serviços de leitura do conteúdo do site.</summary>
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        services.AddSingleton<LastGoodContent>();
        services.AddScoped<SiteContentService>();
        return services;
    }
}
