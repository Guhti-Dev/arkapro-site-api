using System.Threading.RateLimiting;
using ArkaPro.Site.Api.Middleware;
using ArkaPro.Site.Application;
using ArkaPro.Site.Infrastructure;
using ArkaPro.Site.Infrastructure.Caching;
using Microsoft.AspNetCore.HttpOverrides;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddApplication();
builder.Services.AddInfrastructure(builder.Configuration);
builder.Services.AddControllers();

// Navegador: em produção o site chama pela mesma origem (nginx /api/); o CORS cobre só o
// que estiver em Cors__Origins (ex.: o Vite local). Só GET.
var origins = (builder.Configuration["Cors:Origins"] ?? string.Empty)
    .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
    .Select(o => o.TrimEnd('/'))
    .ToArray();
builder.Services.AddCors(o => o.AddDefaultPolicy(p => p.WithOrigins(origins).WithMethods("GET")));

// Limite por IP (o IP real vem do nginx, ver UseForwardedHeaders)
builder.Services.AddRateLimiter(o =>
{
    o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    o.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(ctx => RateLimitPartition.GetFixedWindowLimiter(
        ctx.Connection.RemoteIpAddress?.ToString() ?? "desconhecido",
        _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = builder.Configuration.GetValue("RateLimit:PerMinute", 120),
            Window      = TimeSpan.FromMinutes(1),
        }));
});

// Atrás de dois proxies: nginx da VPS -> nginx do arkapro-site -> esta API (que só é
// acessível pelo site). ForwardLimit 2 pega o IP do visitante, não o da VPS/gateway;
// sem isso todos os visitantes dividiriam o mesmo limite por IP.
builder.Services.Configure<ForwardedHeadersOptions>(o =>
{
    o.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    o.ForwardLimit = 2;
    o.KnownIPNetworks.Clear();
    o.KnownProxies.Clear();
});

builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(c =>
{
    c.SwaggerDoc("v1", new() { Title = "ArkaPro Site API", Version = "v1" });
    var xml = Path.Combine(AppContext.BaseDirectory, $"{typeof(Program).Assembly.GetName().Name}.xml");
    if (File.Exists(xml)) c.IncludeXmlComments(xml);
});

var app = builder.Build();

app.UseForwardedHeaders();
app.UseMiddleware<ExceptionMiddleware>();

// Documentação só em desenvolvimento
if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI(c => { c.SwaggerEndpoint("/swagger/v1/swagger.json", "ArkaPro Site API v1"); c.RoutePrefix = "swagger"; });
}

app.UseCors();
app.UseRateLimiter();

// Saúde: /health (no ar) e /health/details (cache). Sem banco: a origem é o manager.
app.MapGet("/health", () => Results.Text("ok")).DisableRateLimiting();
app.MapGet("/health/details", (ICacheStatus cache) => Results.Json(new
{
    cache = new { status = !cache.Enabled ? "disabled" : cache.Available ? "ok" : "degraded", stats = cache.Stats },
})).DisableRateLimiting();

app.MapControllers();

app.Run();

public partial class Program;
