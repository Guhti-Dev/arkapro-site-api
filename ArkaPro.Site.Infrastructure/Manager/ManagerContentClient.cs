using System.Net.Http.Json;
using System.Text.Json;
using ArkaPro.Site.Application.Contracts;
using ArkaPro.Site.Application.Interfaces;
using ArkaPro.Site.Domain.Exceptions;
using ArkaPro.Site.Infrastructure.Settings;
using Microsoft.Extensions.Options;

namespace ArkaPro.Site.Infrastructure.Manager;

/// <summary>
/// Conteúdo do site no arkapro-manager-api, pela rede interna, com a chave interna de lá
/// (fica só no servidor; o navegador nunca vê). O site-api não tem banco: tudo vem daqui.
/// </summary>
public sealed class ManagerContentClient : IManagerContent
{
    private const string Path = "internal/site/content";
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private readonly HttpClient _http;
    private readonly ManagerSettings _settings;

    public ManagerContentClient(HttpClient http, IOptions<ManagerSettings> settings)
    {
        _http     = http;
        _settings = settings.Value;
    }

    public async Task<SiteContent> GetContentAsync(CancellationToken cancellationToken = default)
    {
        if (_http.BaseAddress is null)
            throw new ServiceUnavailableException("Manager não configurado (Manager__BaseUrl).");

        HttpResponseMessage response;
        try
        {
            response = await SendWithRetryAsync(cancellationToken);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !cancellationToken.IsCancellationRequested)
        {
            throw new ServiceUnavailableException("Manager indisponível no momento.", ex);
        }

        using (response)
        {
            if (!response.IsSuccessStatusCode)
                throw new ServiceUnavailableException($"Manager respondeu {(int)response.StatusCode}.");
            try
            {
                return await response.Content.ReadFromJsonAsync<SiteContent>(Json, cancellationToken)
                    ?? throw new ServiceUnavailableException("Manager respondeu vazio.");
            }
            catch (JsonException ex)
            {
                throw new ServiceUnavailableException("Resposta do manager em formato inesperado.", ex);
            }
        }
    }

    /// <summary>
    /// GET com uma nova tentativa se a conexão cair (ex.: conexão antiga do pool depois que o
    /// manager reiniciou). Só leitura: repetir é seguro. Timeout não repete.
    /// </summary>
    private async Task<HttpResponseMessage> SendWithRetryAsync(CancellationToken cancellationToken)
    {
        for (var attempt = 1; ; attempt++)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, Path);
            request.Headers.Add("X-Api-Key", _settings.ApiKey);
            try
            {
                return await _http.SendAsync(request, cancellationToken);
            }
            catch (HttpRequestException) when (attempt == 1 && !cancellationToken.IsCancellationRequested)
            {
                // tenta de novo numa conexão nova
            }
        }
    }
}
