using Microsoft.EntityFrameworkCore;
using ProibidoEntrada.Application;
using ProibidoEntrada.Domain;
using ProibidoEntrada.Infrastructure.Persistencia;
using ProibidoEntrada.Infrastructure.Seguranca;

namespace ProibidoEntrada.Api;

public sealed record LoginReq(string Cnpj, string Email, string Senha);
public sealed record RefreshReq(string RefreshToken);
public sealed record TrocarSenhaReq(string Atual, string Nova);
public sealed record NovoUsuarioReq(string Nome, string Email, string Senha, Papel Papel);
public sealed record ProjetoReq(string Nome, string? Descricao, string CaminhoRepositorio, ModoPortao ModoPortao);
public sealed record ExcecaoReq(Guid AchadoId, string Justificativa, string Responsavel, string Chamado, DateOnly ValidaAte);
public sealed record HistoriaReq(Guid ProjetoId, string Codigo, string Titulo, string? Descricao, string? CriteriosAceite);
public sealed record CasoReq(string Titulo, string? Passos, string? ResultadoEsperado);
public sealed record ExecucaoReq(TipoExecucao Tipo, ResultadoExecucao Resultado, string? Observacao, string? Evidencia);
public sealed record ExploracaoReq(string Titulo, string? Descricao, Severidade Severidade);
public sealed record VincularReq(Guid CasoId);

static class Validar
{
    public static string Texto(string? v, string campo, int max)
    {
        v = v?.Trim();
        if (string.IsNullOrEmpty(v))
            throw new RegraVioladaException($"Preencha {campo}.");
        if (v.Length > max)
            throw new RegraVioladaException($"{campo} passa de {max} caracteres.");
        return v;
    }

    public static void Papel(IUsuarioAtual u, params Papel[] papeis)
    {
        if (u.Papel is not { } p || (p != Domain.Papel.Dono && !papeis.Contains(p)))
            throw new SemPermissaoException("Seu papel não permite esta ação.");
    }
}

public static class EndpointsAuth
{
    public static void MapAuth(this RouteGroupBuilder g)
    {
        var a = g.MapGroup("/auth");
        a.MapPost("/entrar", async (LoginReq r, ServicoAuth auth, CancellationToken ct) =>
            Results.Ok(await auth.Entrar(r.Cnpj ?? "", r.Email ?? "", r.Senha ?? "", ct)))
            .AllowAnonymous().RequireRateLimiting("login");
        a.MapPost("/renovar", async (RefreshReq r, ServicoAuth auth, CancellationToken ct) =>
            Results.Ok(await auth.Renovar(r.RefreshToken ?? "", ct)))
            .AllowAnonymous().RequireRateLimiting("login");
        a.MapPost("/sair", async (RefreshReq r, ServicoAuth auth) =>
        {
            await auth.Sair(r.RefreshToken ?? "");
            return Results.NoContent();
        }).AllowAnonymous();

        g.MapGet("/eu", async (IUsuarioAtual u, AppDb db, CancellationToken ct) =>
        {
            var usuario = await db.Usuarios.Where(x => x.Id == u.Id)
                .Select(x => new { x.Id, x.Nome, x.Email, Papel = x.Papel.ToString(), Cnpj = x.TenantCnpj })
                .FirstOrDefaultAsync(ct);
            var empresa = await db.Empresas.Where(e => e.Cnpj == u.Cnpj).Select(e => e.Nome).FirstOrDefaultAsync(ct);
            return usuario is null ? Results.Unauthorized() : Results.Ok(new { usuario, empresa });
        });

        g.MapPost("/eu/senha", async (TrocarSenhaReq r, IUsuarioAtual u, AppDb db, CancellationToken ct) =>
        {
            var x = await db.Usuarios.FirstOrDefaultAsync(z => z.Id == u.Id, ct) ?? throw new NaoEncontradoException("Usuário não encontrado.");
            if (!BCrypt.Net.BCrypt.Verify(r.Atual ?? "", x.SenhaHash))
                throw new RegraVioladaException("A senha atual não confere.");
            ServicoAuth.ValidarSenhaNova(r.Nova ?? "");
            x.SenhaHash = ServicoAuth.HashSenha(r.Nova!);
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        });

        var us = g.MapGroup("/usuarios");
        us.MapGet("", async (IUsuarioAtual u, AppDb db, CancellationToken ct) =>
        {
            Validar.Papel(u);
            return Results.Ok(await db.Usuarios.OrderBy(x => x.Nome)
                .Select(x => new { x.Id, x.Nome, x.Email, x.Papel, x.Ativo, x.CriadoEm }).ToListAsync(ct));
        });
        us.MapPost("", async (NovoUsuarioReq r, IUsuarioAtual u, AppDb db, TimeProvider t, CancellationToken ct) =>
        {
            Validar.Papel(u);
            ServicoAuth.ValidarSenhaNova(r.Senha ?? "");
            var email = Validar.Texto(r.Email, "e-mail", 200).ToLowerInvariant();
            if (!email.Contains('@'))
                throw new RegraVioladaException("E-mail inválido.");
            var novo = new Usuario
            {
                Nome = Validar.Texto(r.Nome, "nome", 200),
                Email = email,
                SenhaHash = ServicoAuth.HashSenha(r.Senha!),
                Papel = r.Papel,
                CriadoEm = t.GetUtcNow(),
            };
            db.Usuarios.Add(novo);
            await db.SaveChangesAsync(ct);
            return Results.Created($"/api/v1/usuarios/{novo.Id}", new { novo.Id });
        });
        us.MapPost("/{id:guid}/ativo/{ativo:bool}", async (Guid id, bool ativo, IUsuarioAtual u, AppDb db, CancellationToken ct) =>
        {
            Validar.Papel(u);
            if (id == u.Id && !ativo)
                throw new RegraVioladaException("Você não pode desativar a si mesmo.");
            var x = await db.Usuarios.FirstOrDefaultAsync(z => z.Id == id, ct) ?? throw new NaoEncontradoException("Usuário não encontrado.");
            x.Ativo = ativo;
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        });
    }
}

public static class EndpointsProjetos
{
    public static void MapProjetos(this RouteGroupBuilder g)
    {
        var p = g.MapGroup("/projetos");
        p.MapGet("", async (AppDb db, CancellationToken ct) =>
        {
            var projetos = await db.Projetos.OrderBy(x => x.Nome).ToListAsync(ct);
            var ultimas = await db.Verificacoes
                .Where(v => v.Status != StatusVerificacao.EmAndamento)
                .GroupBy(v => v.ProjetoId)
                .Select(gr => gr.OrderByDescending(v => v.IniciadaEm).First())
                .ToListAsync(ct);
            return Results.Ok(projetos.Select(x => new
            {
                x.Id, x.Nome, x.Descricao, x.CaminhoRepositorio, x.ModoPortao, x.CriadoEm,
                UltimaVerificacao = ultimas.Where(v => v.ProjetoId == x.Id).Select(Resumo).FirstOrDefault(),
            }));
        });
        p.MapPost("", async (ProjetoReq r, IUsuarioAtual u, AppDb db, TimeProvider t, CancellationToken ct) =>
        {
            Validar.Papel(u);
            var novo = new Projeto
            {
                Nome = Validar.Texto(r.Nome, "nome", 120),
                Descricao = r.Descricao?.Trim(),
                CaminhoRepositorio = Validar.Texto(r.CaminhoRepositorio, "caminho do repositório", 500),
                ModoPortao = r.ModoPortao,
                CriadoEm = t.GetUtcNow(),
            };
            db.Projetos.Add(novo);
            await db.SaveChangesAsync(ct);
            return Results.Created($"/api/v1/projetos/{novo.Id}", new { novo.Id });
        });
        p.MapPut("/{id:guid}", async (Guid id, ProjetoReq r, IUsuarioAtual u, AppDb db, CancellationToken ct) =>
        {
            Validar.Papel(u);
            var x = await db.Projetos.FirstOrDefaultAsync(z => z.Id == id, ct) ?? throw new NaoEncontradoException("Projeto não encontrado.");
            x.Nome = Validar.Texto(r.Nome, "nome", 120);
            x.Descricao = r.Descricao?.Trim();
            x.CaminhoRepositorio = Validar.Texto(r.CaminhoRepositorio, "caminho do repositório", 500);
            x.ModoPortao = r.ModoPortao;
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        });

        p.MapGet("/{id:guid}/verificacoes", async (Guid id, AppDb db, CancellationToken ct) =>
            Results.Ok((await db.Verificacoes.Where(v => v.ProjetoId == id)
                .OrderByDescending(v => v.IniciadaEm).Take(50).ToListAsync(ct)).Select(Resumo)));

        // Também é o "portão" para a esteira chamar: 200 com Portao=Barrou significa não deixar entrar.
        p.MapPost("/{id:guid}/verificacoes", async (Guid id, IUsuarioAtual u, ServicoVerificacao s, CancellationToken ct) =>
        {
            Validar.Papel(u, Papel.Qa, Papel.Dev);
            return Results.Ok(Resumo(await s.Executar(id, ct)));
        });

        g.MapGet("/verificacoes/{id:guid}", async (Guid id, AppDb db, ServicoVerificacao s, CancellationToken ct) =>
        {
            var v = await db.Verificacoes.Include(x => x.Achados).FirstOrDefaultAsync(x => x.Id == id, ct)
                ?? throw new NaoEncontradoException("Verificação não encontrada.");
            var integra = await s.ConferirIntegridade(id, ct);
            return Results.Ok(new
            {
                Resumo = Resumo(v),
                EvidenciaIntegra = integra,
                Achados = v.Achados
                    .OrderByDescending(a => a.Severidade).ThenBy(a => a.Regra).ThenBy(a => a.Arquivo).ThenBy(a => a.Linha)
                    .Select(a => new { a.Id, a.Regra, a.Severidade, a.Arquivo, a.Linha, a.Trecho, a.Descricao, a.TemCorrecao, a.CobertoPorExcecao }),
            });
        });

        var e = g.MapGroup("/excecoes");
        e.MapGet("", async (Guid? projetoId, AppDb db, CancellationToken ct) =>
            Results.Ok(await db.Excecoes.Where(x => projetoId == null || x.ProjetoId == projetoId)
                .OrderByDescending(x => x.AprovadaEm).ToListAsync(ct)));
        // Deixar passar exige justificativa, responsável, chamado, validade e a aprovação do dono.
        e.MapPost("", async (ExcecaoReq r, IUsuarioAtual u, AppDb db, TimeProvider t, CancellationToken ct) =>
        {
            Validar.Papel(u);
            var achado = await db.Achados.FirstOrDefaultAsync(a => a.Id == r.AchadoId, ct) ?? throw new NaoEncontradoException("Achado não encontrado.");
            var verif = await db.Verificacoes.FirstAsync(v => v.Id == achado.VerificacaoId, ct);
            var hoje = DateOnly.FromDateTime(t.GetUtcNow().UtcDateTime);
            if (r.ValidaAte <= hoje || r.ValidaAte > hoje.AddDays(180))
                throw new RegraVioladaException("A validade precisa ser futura e de no máximo 180 dias.");
            var ex = new Excecao
            {
                ProjetoId = verif.ProjetoId,
                ImpressaoDigital = achado.ImpressaoDigital,
                Resumo = $"{achado.Regra} em {achado.Arquivo}" + (achado.Linha is { } l ? $":{l}" : ""),
                Justificativa = Validar.Texto(r.Justificativa, "justificativa", 2000),
                Responsavel = Validar.Texto(r.Responsavel, "responsável", 200),
                Chamado = Validar.Texto(r.Chamado, "chamado", 200),
                AprovadaPor = u.Id!.Value,
                AprovadaEm = t.GetUtcNow(),
                ValidaAte = r.ValidaAte,
            };
            db.Excecoes.Add(ex);
            await db.SaveChangesAsync(ct);
            return Results.Created($"/api/v1/excecoes/{ex.Id}", new { ex.Id });
        });
        e.MapPost("/{id:guid}/revogar", async (Guid id, IUsuarioAtual u, AppDb db, CancellationToken ct) =>
        {
            Validar.Papel(u);
            var x = await db.Excecoes.FirstOrDefaultAsync(z => z.Id == id, ct) ?? throw new NaoEncontradoException("Exceção não encontrada.");
            x.Revogada = true;
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        });
    }

    static object Resumo(Verificacao v) => new
    {
        v.Id, v.ProjetoId, v.IniciadaEm, v.ConcluidaEm, v.Status, v.ModoNaHora, v.Portao, v.ArquivosLidos,
        v.Criticos, v.Altos, v.Medios, v.Baixos, v.BarrariaSeAtivo, v.CobertosPorExcecao, v.HashEvidencia, v.Erro,
    };
}

public static class EndpointsQa
{
    public static void MapQa(this RouteGroupBuilder g)
    {
        var h = g.MapGroup("/historias");
        h.MapGet("", async (Guid? projetoId, AppDb db, CancellationToken ct) =>
        {
            var lista = await db.Historias.Where(x => projetoId == null || x.ProjetoId == projetoId)
                .OrderByDescending(x => x.CriadoEm)
                .Select(x => new
                {
                    x.Id, x.ProjetoId, x.Codigo, x.Titulo, x.CriadoEm,
                    Casos = x.Casos.Count,
                    Aprovados = x.Casos.Count(c => c.Status == StatusCaso.Aprovado),
                    Reprovados = x.Casos.Count(c => c.Status == StatusCaso.Reprovado),
                    Bloqueados = x.Casos.Count(c => c.Status == StatusCaso.Bloqueado),
                }).ToListAsync(ct);
            return Results.Ok(lista);
        });
        h.MapPost("", async (HistoriaReq r, IUsuarioAtual u, AppDb db, TimeProvider t, CancellationToken ct) =>
        {
            Validar.Papel(u, Papel.Qa);
            if (!await db.Projetos.AnyAsync(p => p.Id == r.ProjetoId, ct))
                throw new NaoEncontradoException("Projeto não encontrado.");
            var x = new Historia
            {
                ProjetoId = r.ProjetoId,
                Codigo = Validar.Texto(r.Codigo, "código", 40),
                Titulo = Validar.Texto(r.Titulo, "título", 300),
                Descricao = r.Descricao,
                CriteriosAceite = r.CriteriosAceite,
                CriadoEm = t.GetUtcNow(),
            };
            db.Historias.Add(x);
            await db.SaveChangesAsync(ct);
            return Results.Created($"/api/v1/historias/{x.Id}", new { x.Id });
        });
        h.MapGet("/{id:guid}", async (Guid id, AppDb db, CancellationToken ct) =>
        {
            var x = await db.Historias.Include(z => z.Casos).ThenInclude(c => c.Execucoes)
                .AsSplitQuery().FirstOrDefaultAsync(z => z.Id == id, ct)
                ?? throw new NaoEncontradoException("História não encontrada.");
            var defeitos = await db.Defeitos.Where(d => d.HistoriaId == id).OrderByDescending(d => d.CriadoEm).ToListAsync(ct);
            return Results.Ok(new
            {
                x.Id, x.ProjetoId, x.Codigo, x.Titulo, x.Descricao, x.CriteriosAceite,
                Casos = x.Casos.OrderBy(c => c.CriadoEm).Select(c => new
                {
                    c.Id, c.Titulo, c.Passos, c.ResultadoEsperado, c.Status, c.NaRegressao,
                    Execucoes = c.Execucoes.OrderByDescending(e => e.Em).Take(20)
                        .Select(e => new { e.Id, e.Tipo, e.Resultado, e.Observacao, e.Evidencia, e.Em }),
                }),
                Defeitos = defeitos,
            });
        });
        h.MapPost("/{id:guid}/casos", async (Guid id, CasoReq r, IUsuarioAtual u, AppDb db, TimeProvider t, CancellationToken ct) =>
        {
            Validar.Papel(u, Papel.Qa);
            if (!await db.Historias.AnyAsync(x => x.Id == id, ct))
                throw new NaoEncontradoException("História não encontrada.");
            var c = new CasoTeste
            {
                HistoriaId = id,
                Titulo = Validar.Texto(r.Titulo, "título", 300),
                Passos = r.Passos,
                ResultadoEsperado = r.ResultadoEsperado,
                CriadoEm = t.GetUtcNow(),
            };
            db.Casos.Add(c);
            await db.SaveChangesAsync(ct);
            return Results.Created($"/api/v1/casos/{c.Id}", new { c.Id });
        });
        h.MapPost("/{id:guid}/exploracao", async (Guid id, ExploracaoReq r, CicloQa qa, CancellationToken ct) =>
            Results.Ok(await qa.RascunhoDaExploracao(id, Validar.Texto(r.Titulo, "título", 300), r.Descricao, r.Severidade, ct)));

        g.MapPost("/casos/{id:guid}/execucoes", async (Guid id, ExecucaoReq r, CicloQa qa, CancellationToken ct) =>
            Results.Ok(await qa.RegistrarExecucao(id, r.Tipo, r.Resultado, r.Observacao, r.Evidencia, ct)));
        g.MapPost("/casos/{id:guid}/regressao", async (Guid id, CicloQa qa, CancellationToken ct) =>
        {
            await qa.PromoverRegressao(id, ct);
            return Results.NoContent();
        });
        g.MapGet("/regressao", async (Guid? projetoId, AppDb db, CancellationToken ct) =>
            Results.Ok(await (from c in db.Casos
                              join hi in db.Historias on c.HistoriaId equals hi.Id
                              where c.NaRegressao && (projetoId == null || hi.ProjetoId == projetoId)
                              orderby hi.Codigo, c.Titulo
                              select new { c.Id, c.Titulo, c.Status, Historia = hi.Codigo, hi.ProjetoId }).ToListAsync(ct)));

        var d = g.MapGroup("/defeitos");
        d.MapGet("", async (StatusDefeito? status, AppDb db, CancellationToken ct) =>
            Results.Ok(await (from x in db.Defeitos
                              join hi in db.Historias on x.HistoriaId equals hi.Id
                              where status == null || x.Status == status
                              orderby x.CriadoEm descending
                              select new { x.Id, x.Titulo, x.Status, x.Severidade, x.DaExploracao, x.CasoId, x.CriadoEm, x.HistoriaId, Historia = hi.Codigo })
                .Take(300).ToListAsync(ct)));
        d.MapPost("/{id:guid}/publicar", async (Guid id, CicloQa qa, CancellationToken ct) => Results.Ok(await qa.Publicar(id, ct)));
        d.MapPost("/{id:guid}/descartar", async (Guid id, CicloQa qa, CancellationToken ct) => Results.Ok(await qa.Descartar(id, ct)));
        d.MapPost("/{id:guid}/corrigido", async (Guid id, CicloQa qa, CancellationToken ct) => Results.Ok(await qa.MarcarCorrigido(id, ct)));
        d.MapPost("/{id:guid}/fechar", async (Guid id, CicloQa qa, CancellationToken ct) => Results.Ok(await qa.Fechar(id, ct)));
        d.MapPost("/{id:guid}/vincular", async (Guid id, VincularReq r, CicloQa qa, CancellationToken ct) => Results.Ok(await qa.VincularCaso(id, r.CasoId, ct)));
    }
}

public static class EndpointsPainel
{
    public static void MapPainel(this RouteGroupBuilder g)
    {
        g.MapGet("/painel", async (AppDb db, TimeProvider t, CancellationToken ct) =>
        {
            var casos = await db.Casos.GroupBy(c => c.Status).Select(x => new { Status = x.Key, Total = x.Count() }).ToListAsync(ct);
            var defeitos = await db.Defeitos.GroupBy(c => c.Status).Select(x => new { Status = x.Key, Total = x.Count() }).ToListAsync(ct);
            var regressao = await db.Casos.CountAsync(c => c.NaRegressao, ct);
            var historias = await db.Historias.CountAsync(ct);
            var hoje = DateOnly.FromDateTime(t.GetUtcNow().UtcDateTime);
            var vencendo = await db.Excecoes.CountAsync(e => !e.Revogada && e.ValidaAte >= hoje && e.ValidaAte <= hoje.AddDays(7), ct);
            var projetos = await db.Projetos.OrderBy(p => p.Nome).Select(p => new { p.Id, p.Nome, p.ModoPortao }).ToListAsync(ct);
            var ultimas = await db.Verificacoes.Where(v => v.Status == StatusVerificacao.Concluida)
                .GroupBy(v => v.ProjetoId).Select(gr => gr.OrderByDescending(v => v.IniciadaEm).First()).ToListAsync(ct);
            return Results.Ok(new
            {
                historias, regressao, vencendo, casos, defeitos,
                projetos = projetos.Select(p => new
                {
                    p.Id, p.Nome, p.ModoPortao,
                    Ultima = ultimas.Where(v => v.ProjetoId == p.Id).Select(v => new
                    {
                        v.Id, v.IniciadaEm, v.Portao, v.Criticos, v.Altos, v.Medios, v.Baixos, v.BarrariaSeAtivo, v.ArquivosLidos,
                    }).FirstOrDefault(),
                }),
            });
        });

        g.MapGet("/seguranca", async (ServicoSeguranca s, CancellationToken ct) => Results.Ok(await s.Resumo(ct)));

        // Tempo de cada tarefa em dev/hml/prod, voltas e DORA. Quem precisa de ajuda não fica exposto para todo o time.
        g.MapGet("/entregas", async (string? repositorio, int? dias, IUsuarioAtual u, ServicoEntregas s, CancellationToken ct) =>
        {
            Validar.Papel(u, Papel.TechLead, Papel.Gestor, Papel.Auditor);
            return Results.Ok(await s.Resumo(string.IsNullOrWhiteSpace(repositorio) ? null : repositorio, dias ?? 90, ct));
        });

        // IA: custo e tempo por tarefa, jeito de pedir, governança e o que fazer. Mesmo público das entregas.
        g.MapGet("/ia", async (int? dias, IUsuarioAtual u, ServicoIa s, CancellationToken ct) =>
        {
            Validar.Papel(u, Papel.TechLead, Papel.Gestor, Papel.Auditor);
            return Results.Ok(await s.Resumo(dias ?? 30, ct));
        });
        g.MapGet("/ia/chaves", async (ServicoIa s, CancellationToken ct) => Results.Ok(await s.Chaves(ct)));
        g.MapPost("/ia/chaves", async (NovaChaveIaReq r, ServicoIa s, CancellationToken ct) => Results.Ok(await s.CriarChave(r.Dev ?? "", ct)));
        g.MapDelete("/ia/chaves/{id:guid}", async (Guid id, ServicoIa s, CancellationToken ct) =>
        {
            await s.Revogar(id, ct);
            return Results.NoContent();
        });

        g.MapGet("/auditoria", async (IUsuarioAtual u, AppDb db, CancellationToken ct) =>
        {
            Validar.Papel(u, Papel.Auditor);
            return Results.Ok(await db.Auditoria.Where(a => a.TenantCnpj == u.Cnpj)
                .OrderByDescending(a => a.Id).Take(300).ToListAsync(ct));
        });
        // Recalcula a cadeia de hash da empresa: qualquer linha alterada ou apagada aparece aqui.
        g.MapGet("/auditoria/integridade", async (IUsuarioAtual u, AppDb db, CancellationToken ct) =>
        {
            Validar.Papel(u, Papel.Auditor);
            var anterior = "";
            long conferidas = 0;
            await foreach (var r in db.Auditoria.Where(a => a.TenantCnpj == u.Cnpj).OrderBy(a => a.Id).AsNoTracking().AsAsyncEnumerable().WithCancellation(ct))
            {
                if (r.HashAnterior != anterior || AppDb.HashDoRegistro(r) != r.Hash)
                    return Results.Ok(new { integra = false, conferidas, quebraEm = r.Id });
                anterior = r.Hash;
                conferidas++;
            }
            return Results.Ok(new { integra = true, conferidas, quebraEm = (long?)null });
        });
    }
}

public sealed record NovaChaveIaReq(string? Dev);
