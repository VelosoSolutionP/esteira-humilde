using System.Security.Claims;
using System.Text.Encodings.Web;
using System.Text.Json;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ProibidoEntrada.Application;
using ProibidoEntrada.Contratos;
using ProibidoEntrada.Domain;
using ProibidoEntrada.Infrastructure.Persistencia;
using ProibidoEntrada.Infrastructure.Seguranca;
using StackExchange.Redis;

namespace ProibidoEntrada.Api;

/// <summary>
/// Credencial do agente: "Authorization: Agente {id}.{segredo}". É outro esquema, separado do JWT das pessoas:
/// o segredo do agente não abre nenhuma tela, e o token de uma pessoa não fala pelo agente.
/// </summary>
public sealed class EsquemaAgente(
    IOptionsMonitor<AuthenticationSchemeOptions> o, ILoggerFactory l, UrlEncoder e, ServicoAgentes agentes)
    : AuthenticationHandler<AuthenticationSchemeOptions>(o, l, e)
{
    public const string Nome = "Agente";
    public const string Politica = "agente";

    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var cab = Request.Headers.Authorization.ToString();
        if (!cab.StartsWith(Nome + " ", StringComparison.Ordinal))
            return AuthenticateResult.NoResult();
        var valor = cab[(Nome.Length + 1)..].Trim();
        var ponto = valor.IndexOf('.');
        if (ponto <= 0 || !Guid.TryParse(valor[..ponto], out var id) || valor.Length > 200)
            return AuthenticateResult.Fail("credencial malformada");

        var a = await agentes.Autenticar(id, valor[(ponto + 1)..], Context.RequestAborted);
        if (a is null)
            return AuthenticateResult.Fail("credencial inválida");

        var identidade = new ClaimsIdentity(
            [new Claim("sub", a.Id.ToString()), new Claim(Claims.Tenant, a.TenantCnpj), new Claim("tipo", "agente")], Nome);
        return AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identidade), Nome));
    }
}

/// <summary>
/// Chave da máquina do dev: "Authorization: ChaveIa {id}.{segredo}". Só manda sessão de IA; não abre tela nenhuma.
/// </summary>
public sealed class EsquemaChaveIa(
    IOptionsMonitor<AuthenticationSchemeOptions> o, ILoggerFactory l, UrlEncoder e, ServicoIa ia)
    : AuthenticationHandler<AuthenticationSchemeOptions>(o, l, e)
{
    public const string Nome = "ChaveIa";
    public const string Politica = "chave-ia";

    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var cab = Request.Headers.Authorization.ToString();
        if (!cab.StartsWith(Nome + " ", StringComparison.Ordinal))
            return AuthenticateResult.NoResult();
        var valor = cab[(Nome.Length + 1)..].Trim();
        var ponto = valor.IndexOf('.');
        if (ponto <= 0 || !Guid.TryParse(valor[..ponto], out var id) || valor.Length > 200)
            return AuthenticateResult.Fail("credencial malformada");
        var c = await ia.Autenticar(id, valor[(ponto + 1)..], Context.RequestAborted);
        if (c is null)
            return AuthenticateResult.Fail("credencial inválida");
        var identidade = new ClaimsIdentity(
            [new Claim("sub", c.Id.ToString()), new Claim(Claims.Tenant, c.TenantCnpj), new Claim("tipo", "chave-ia")], Nome);
        return AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identidade), Nome));
    }
}

public static class EndpointsAgente
{
    public const int IntervaloBatidaSegundos = 30;
    public const int IntervaloDescobertaMinutos = 360;
    static readonly TimeSpan Online = TimeSpan.FromSeconds(IntervaloBatidaSegundos * 4);

    static string ChaveVisto(Guid id) => $"pe:agente:visto:{id}";

    /// <summary>Rotas que o agente chama. Ficam em /api/agente/v1, fora da ponte do site.</summary>
    public static void MapAgente(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/agente/v1");

        g.MapPost("/matricular", async (PedidoMatricula p, ServicoAgentes s, CancellationToken ct) =>
            Results.Ok(await s.Matricular(p, ct)))
            .AllowAnonymous().RequireRateLimiting("login");

        var autenticado = g.MapGroup("").RequireAuthorization(EsquemaAgente.Politica);

        // Batida: o agente avisa que está vivo e pergunta se tem pedido. Fica no Redis (não vira linha de auditoria a cada 30 s).
        autenticado.MapPost("/batida", async (Batida b, IUsuarioAtual u, AppDb db, IConnectionMultiplexer redis, CancellationToken ct) =>
        {
            var id = u.Id!.Value;
            await redis.GetDatabase().StringSetAsync(ChaveVisto(id), DateTimeOffset.UtcNow.ToUnixTimeSeconds(), TimeSpan.FromDays(30));
            var pedido = await db.Agentes.Where(a => a.Id == id).Select(a => a.DescobrirAgora).FirstOrDefaultAsync(ct);
            return Results.Ok(new RespostaBatida(pedido, IntervaloBatidaSegundos, IntervaloDescobertaMinutos));
        });

        autenticado.MapPost("/inventario", async (HttpContext ctx, IUsuarioAtual u, ServicoAgentes s, CancellationToken ct) =>
        {
            var inv = await JsonSerializer.DeserializeAsync<Inventario>(ctx.Request.Body, ServicoAgentes.Json, ct)
                ?? throw new RegraVioladaException("Inventário vazio.");
            var d = await s.ReceberInventario(u.Id!.Value, inv, ct);
            return Results.Ok(new { d.Id, d.Nota, d.Criticos, d.Altos, d.Medios, d.Baixos, d.Novos, d.Resolvidos });
        }).WithMetadata(new RequestSizeLimitAttribute(16 * 1024 * 1024));

        // Resumo de uma sessão de IA, mandado pela máquina do dev no fim da sessão. Só números.
        app.MapPost("/api/ia/v1/sessoes", async (SessaoRecebida s, IUsuarioAtual u, ServicoIa ia, CancellationToken ct) =>
        {
            var x = await ia.Receber(u.Id!.Value, s, ct);
            return Results.Ok(new { x.Id, x.Tarefa, x.CustoUsd, x.NotaPrompt });
        }).RequireAuthorization(EsquemaChaveIa.Politica).WithMetadata(new RequestSizeLimitAttribute(64 * 1024));
    }

    /// <summary>Telas do painel: instalar, listar, pedir descoberta, ver diagnóstico.</summary>
    public static void MapInfra(this RouteGroupBuilder g)
    {
        var a = g.MapGroup("/agentes");

        a.MapGet("", async (AppDb db, IConnectionMultiplexer redis, CancellationToken ct) =>
        {
            var lista = await db.Agentes.OrderBy(x => x.Nome).ToListAsync(ct);
            var ids = lista.Select(x => x.Id).ToList();
            var ultimas = await db.Descobertas.Where(d => ids.Contains(d.AgenteId))
                .GroupBy(d => d.AgenteId)
                .Select(gr => gr.OrderByDescending(d => d.RecebidaEm)
                    .Select(d => new { d.AgenteId, d.Id, d.Nota, d.Criticos, d.Altos, d.Medios, d.Baixos, d.RecebidaEm }).First())
                .ToListAsync(ct);
            var vistos = lista.Count == 0
                ? []
                : await redis.GetDatabase().StringGetAsync(lista.Select(x => (RedisKey)ChaveVisto(x.Id)).ToArray());
            var agora = DateTimeOffset.UtcNow;
            return Results.Ok(lista.Select((x, i) =>
            {
                DateTimeOffset? visto = vistos[i].TryParse(out long seg) ? DateTimeOffset.FromUnixTimeSeconds(seg) : null;
                return new
                {
                    x.Id, x.Nome, x.Host, x.Versao, x.CriadoEm, x.UltimaDescoberta, x.DescobrirAgora, x.Revogado,
                    VistoEm = visto,
                    Online = !x.Revogado && visto is { } v && agora - v < Online,
                    Ultima = ultimas.FirstOrDefault(d => d.AgenteId == x.Id),
                };
            }));
        });

        a.MapPost("/matriculas", async (NovaMatriculaReq r, HttpContext ctx, ServicoAgentes s, IConfiguration cfg, CancellationToken ct) =>
        {
            var m = await s.CriarMatricula(r.Nome ?? "", ct);
            var painel = cfg["Agente:EnderecoPublicoPainel"] ?? $"{ctx.Request.Scheme}://{ctx.Request.Host}";
            return Results.Ok(new { m.Id, m.Token, m.ExpiraEm, Painel = painel });
        });

        a.MapPost("/{id:guid}/descobrir", async (Guid id, IUsuarioAtual u, AppDb db, CancellationToken ct) =>
        {
            Validar.Papel(u, Papel.Qa, Papel.Dev);
            var x = await db.Agentes.FirstOrDefaultAsync(z => z.Id == id, ct) ?? throw new NaoEncontradoException("Agente não encontrado.");
            if (x.Revogado)
                throw new RegraVioladaException("Agente revogado.");
            x.DescobrirAgora = true;
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        });

        a.MapPost("/{id:guid}/revogar", async (Guid id, IUsuarioAtual u, AppDb db, CancellationToken ct) =>
        {
            Validar.Papel(u);
            var x = await db.Agentes.FirstOrDefaultAsync(z => z.Id == id, ct) ?? throw new NaoEncontradoException("Agente não encontrado.");
            x.Revogado = true;
            x.DescobrirAgora = false;
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        });

        a.MapGet("/{id:guid}/descobertas", async (Guid id, AppDb db, CancellationToken ct) =>
            Results.Ok(await db.Descobertas.Where(d => d.AgenteId == id).OrderByDescending(d => d.RecebidaEm).Take(100)
                .Select(d => new { d.Id, d.RecebidaEm, d.ColetadaEm, d.Nota, d.Criticos, d.Altos, d.Medios, d.Baixos, d.Novos, d.Resolvidos })
                .ToListAsync(ct)));

        g.MapGet("/descobertas/{id:guid}", async (Guid id, AppDb db, CancellationToken ct) =>
        {
            var d = await db.Descobertas.Include(x => x.Riscos).AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct)
                ?? throw new NaoEncontradoException("Descoberta não encontrada.");
            var agente = await db.Agentes.Where(x => x.Id == d.AgenteId).Select(x => new { x.Id, x.Nome, x.Host }).FirstAsync(ct);

            var anteriorId = await db.Descobertas.Where(x => x.AgenteId == d.AgenteId && x.RecebidaEm < d.RecebidaEm)
                .OrderByDescending(x => x.RecebidaEm).Select(x => (Guid?)x.Id).FirstOrDefaultAsync(ct);
            var agoraDigitais = d.Riscos.Select(r => r.ImpressaoDigital).ToHashSet();
            var resolvidos = anteriorId is null
                ? []
                : await db.Riscos.Where(r => r.DescobertaId == anteriorId && !agoraDigitais.Contains(r.ImpressaoDigital))
                    .Select(r => new { r.Codigo, r.Ativo, r.Detalhe }).ToListAsync(ct);

            var inv = JsonSerializer.Deserialize<Inventario>(d.Inventario, ServicoAgentes.Json) ?? new Inventario();
            return Results.Ok(new
            {
                d.Id, d.RecebidaEm, d.ColetadaEm, d.Nota, d.Criticos, d.Altos, d.Medios, d.Baixos, d.Novos, d.Resolvidos,
                d.HashInventario,
                Integra = ServicoAgentes.Sha256(d.Inventario) == d.HashInventario,
                Agente = agente,
                Avisos = JsonSerializer.Deserialize<List<string>>(d.Avisos) ?? [],
                Resumo = new
                {
                    Servidor = inv.Host is null ? null : new { inv.Host.Nome, inv.Host.Sistema, inv.Host.Kernel, inv.Host.HorasLigado, Portas = inv.Host.Portas.Count(p => !p.SoLocal), inv.Host.Firewall, inv.Host.Discos },
                    Containers = inv.Containers.Count,
                    Rodando = inv.Containers.Count(c => c.Estado == "running"),
                    Repositorios = inv.Repositorios.Select(r => new { r.Caminho, r.Provedor, r.Pipelines, r.Stack, r.ArquivosLidos }),
                    Certificados = inv.Certificados.Count,
                    ContasGit = inv.ContasGit.Select(c => new { c.Provedor, c.Conta, c.Conectou, Repos = c.Repos.Count }),
                },
                Riscos = d.Riscos
                    .OrderByDescending(r => r.Severidade).ThenBy(r => r.Ativo).ThenBy(r => r.Codigo)
                    .Select(r =>
                    {
                        var regra = Catalogo.Regra(r.Codigo);
                        return new
                        {
                            r.Id, r.Codigo, r.Categoria, r.Severidade, r.Ativo, r.Detalhe, r.Arquivo, r.Linha, r.Trecho, r.Novo,
                            regra.Titulo, regra.Porque, regra.ComoCorrigir, regra.Referencia,
                        };
                    }),
                ResolvidosDesdeAnterior = resolvidos.Select(r => new { r.Codigo, Catalogo.Regra(r.Codigo).Titulo, r.Ativo, r.Detalhe }),
            });
        });

        g.MapGet("/catalogo", () => Results.Ok(Catalogo.Todas));
    }
}

public sealed record NovaMatriculaReq(string? Nome);
