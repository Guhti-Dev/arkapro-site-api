using ArkaPro.Site.Application.Contracts;
using ArkaPro.Site.Application.Services;
using ArkaPro.Site.Domain.Exceptions;
using Microsoft.AspNetCore.Mvc;

namespace ArkaPro.Site.Api.Controllers;

/// <summary>
/// Conteúdo do site (arkapro.com.br), só leitura: botões do WhatsApp, planos com preços,
/// dúvidas e parâmetros. Tudo vem do arkapro-manager-api e fica em cache (Redis).
/// </summary>
[ApiController]
[Route("api/site")]
[ResponseCache(Duration = 60, Location = ResponseCacheLocation.Any)]
public class SiteController : ControllerBase
{
    private readonly SiteContentService _content;

    public SiteController(SiteContentService content) => _content = content;

    /// <summary>Tudo numa chamada (é a que o site usa).</summary>
    [HttpGet("content")]
    [ProducesResponseType(typeof(SiteContent), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> Content(CancellationToken ct) => Ok(await _content.GetAsync(ct));

    /// <summary>Botões do WhatsApp (telefone e mensagem).</summary>
    [HttpGet("contacts")]
    [ProducesResponseType(typeof(IReadOnlyList<SiteContact>), StatusCodes.Status200OK)]
    public async Task<IActionResult> Contacts(CancellationToken ct) => Ok((await _content.GetAsync(ct)).Contacts);

    /// <summary>Um botão pela chave (geral, especialista, demo, suporte, plano).</summary>
    [HttpGet("contacts/{key}")]
    [ProducesResponseType(typeof(SiteContact), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Contact(string key, CancellationToken ct) =>
        Ok((await _content.GetAsync(ct)).Contacts.FirstOrDefault(c => string.Equals(c.Key, key, StringComparison.OrdinalIgnoreCase))
            ?? throw new NotFoundException("Contato não encontrado."));

    /// <summary>Planos públicos, na ordem do painel.</summary>
    [HttpGet("plans")]
    [ProducesResponseType(typeof(IReadOnlyList<SitePlan>), StatusCodes.Status200OK)]
    public async Task<IActionResult> Plans(CancellationToken ct) => Ok((await _content.GetAsync(ct)).Plans);

    /// <summary>
    /// Plano pelo código do link de divulgação (arkapro.com.br/plano/TC4A6KA): qualquer plano ativo,
    /// público ou não. 404 = código não existe.
    /// </summary>
    [HttpGet("plans/{code}")]
    [ProducesResponseType(typeof(SitePlanPage), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> Plan(string code, CancellationToken ct) => Ok(await _content.GetPlanAsync(code, ct));

    [HttpGet("faq")]
    [ProducesResponseType(typeof(IReadOnlyList<SiteFaq>), StatusCodes.Status200OK)]
    public async Task<IActionResult> Faq(CancellationToken ct) => Ok((await _content.GetAsync(ct)).Faq);
}
