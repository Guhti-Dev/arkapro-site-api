namespace ArkaPro.Site.Application.Contracts;

// Mesmo formato da rota interna GET /internal/site/content do arkapro-manager-api
// (PublicSiteContent): o site-api só repassa, com cache.

/// <summary>Tudo que o site mostra, numa resposta só.</summary>
public sealed record SiteContent(
    IReadOnlyList<SiteContact> Contacts,
    IReadOnlyList<SitePlan> Plans,
    IReadOnlyList<SiteFaq> Faq,
    IReadOnlyDictionary<string, string?> Parameters,
    DateTime GeneratedAt);

/// <summary>Botão do WhatsApp. Chaves: geral, especialista, demo, suporte, plano ({plano} e {cobranca} na mensagem).</summary>
public sealed record SiteContact(string Key, string Phone, string Message);

/// <param name="YearlyPrice">Total do ano.</param>
/// <param name="YearlyMonthlyPrice">Mensal equivalente no plano anual (o que o site mostra).</param>
public sealed record SitePlan(
    string Code, string Name, string? Description, string? Tagline, decimal MonthlyPrice, decimal YearlyPrice,
    decimal YearlyMonthlyPrice, bool IsHighlighted, string? ButtonText, IReadOnlyList<string> Items);

public sealed record SiteFaq(string Question, string Answer);

/// <summary>Página de divulgação do plano (arkapro.com.br/plano/{código}): qualquer plano ativo, público ou não.</summary>
public sealed record SitePlanPage(SitePlan Plan, int TrialDays, bool IsPublic, int? MaxUsers, int? MaxBudgetsPerMonth);

/// <summary>Como fica no cache (Plan nulo = o manager disse que o código não existe).</summary>
public sealed record SitePlanLookup(SitePlanPage? Plan);
