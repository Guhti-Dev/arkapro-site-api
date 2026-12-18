# arkapro-site-api

API **só de leitura** que entrega ao site (**arkapro.com.br**) o conteúdo editável pelo painel, em .NET 10:

- número e mensagem de cada botão do WhatsApp ("Fale com um especialista", "Comece grátis", suporte…);
- planos com preços (da tabela `PLANO` do manager) e a apresentação no site (frase, botão, destaque, itens);
- dúvidas frequentes;
- parâmetros avulsos (e-mail de contato, endereço do app).

**Não tem banco.** Tudo vem do **arkapro-manager-api** pela rede interna (`GET /internal/site/content`, com
`X-Api-Key`). As tabelas (`CONTATO_SITE`, `PLANO_SITE`, `PLANO_SITE_ITEM`, `PERGUNTA_FREQUENTE`, `PARAMETRO_SITE`)
ficam no banco do manager e são editadas na tela **Site** do painel.

## Estrutura (mesmo padrão dos outros serviços)

| Projeto | Papel |
|---|---|
| `ArkaPro.Site.Domain` | Exceções |
| `ArkaPro.Site.Application` | Contratos da resposta, serviço de leitura com cache |
| `ArkaPro.Site.Infrastructure` | Cliente do manager (HttpClient com nova tentativa), Redis |
| `ArkaPro.Site.Api` | Controller, erros, CORS, limite por IP, saúde |

## Rotas (todas GET, sem login)

| Rota | Retorno |
|---|---|
| `/api/site/content` | Tudo numa chamada (é a que o site usa) |
| `/api/site/contacts` · `/api/site/contacts/{chave}` | Botões do WhatsApp (`geral`, `especialista`, `demo`, `suporte`, `plano`) |
| `/api/site/plans` | Planos públicos e ativos, na ordem do painel (`yearlyMonthlyPrice` = anual ÷ 12) |
| `/api/site/faq` | Dúvidas |
| `/health` · `/health/details` | Saúde e estado do cache |

## Cache (mesma estratégia do manager e do arkapro-api)

1. **Redis** (`arka:site:e{epoch}:content`, `Cache__Seconds` = 60 s): a maioria das visitas para aqui.
2. **Manager**: também guarda a resposta no Redis dele, com versão que o painel invalida a cada edição — só lê o
   banco depois de alguma alteração.
3. **Manager fora**: serve a última cópia boa (memória, depois `arka:site:content:last`, sem TTL).
4. **Sem nenhuma cópia**: 503, e o site mostra o conteúdo fixo que já vem no HTML.

Redis fora ou sem connection string: vai direto à origem (fail-open, circuit breaker de 30 s).
Alteração no painel chega ao site em até ~1 minuto.

## Rodar local

```bash
dotnet run --project ArkaPro.Site.Api   # http://localhost:5147 · Swagger em /swagger
```

O `appsettings.Development.json` aponta para o manager local (`http://localhost:5148`, chave `dev-chave-local`).
No site, `npm run dev` já repassa `/api` para cá.

## Variáveis de ambiente (VPS)

| Variável | Uso |
|---|---|
| `Manager__BaseUrl` | `http://arkapro-manager-api:8080` (**obrigatória**) |
| `Manager__ApiKey` | = `Internal__ApiKey` do manager (**obrigatória**) |
| `Redis__ConnectionString` / `Redis__KeyPrefix` | Cache (padrão do prefixo: `arka:site`) |
| `Cache__Seconds` | Tempo do conteúdo no Redis (padrão 60) |
| `Cors__Origins` | Origens de navegador aceitas (padrão: o site) |
| `RateLimit__PerMinute` | Limite por IP (padrão 120) |

## Docker

```bash
../publicar.sh site-api 1.0.0
```

O site chama pela mesma origem: o nginx do container do site repassa `arkapro.com.br/api/` para
`arkapro-site-api:8080`.
