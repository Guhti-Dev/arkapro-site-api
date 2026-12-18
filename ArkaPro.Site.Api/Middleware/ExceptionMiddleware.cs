using System.Net;
using System.Text.Json;
using ArkaPro.Site.Domain.Exceptions;

namespace ArkaPro.Site.Api.Middleware;

/// <summary>Erros → respostas JSON no mesmo formato das outras APIs da Arka (type/title/status).</summary>
public class ExceptionMiddleware
{
    private readonly RequestDelegate _next;
    private readonly ILogger<ExceptionMiddleware> _logger;

    public ExceptionMiddleware(RequestDelegate next, ILogger<ExceptionMiddleware> logger)
    {
        _next   = next;
        _logger = logger;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        try
        {
            await _next(context);
        }
        catch (NotFoundException ex)
        {
            await Write(context, HttpStatusCode.NotFound, new { type = "not_found", title = ex.Message, status = 404 });
        }
        catch (ServiceUnavailableException ex)
        {
            _logger.LogWarning(ex, "Conteúdo indisponível em {Path}", context.Request.Path);
            await Write(context, HttpStatusCode.ServiceUnavailable, new { type = "service_unavailable", title = "Conteúdo indisponível no momento.", status = 503 });
        }
        catch (Exception ex) when (!context.RequestAborted.IsCancellationRequested)
        {
            _logger.LogError(ex, "Erro não tratado em {Path}", context.Request.Path);
            await Write(context, HttpStatusCode.InternalServerError, new { type = "server_error", title = "Erro interno. Tente novamente.", status = 500 });
        }
    }

    private static async Task Write(HttpContext context, HttpStatusCode status, object body)
    {
        if (context.Response.HasStarted) return;
        context.Response.StatusCode  = (int)status;
        context.Response.ContentType = "application/json";
        context.Response.Headers.CacheControl = "no-store";
        await context.Response.WriteAsync(JsonSerializer.Serialize(body, JsonSerializerOptions.Web));
    }
}
