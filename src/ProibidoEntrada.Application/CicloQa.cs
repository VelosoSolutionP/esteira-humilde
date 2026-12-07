using Microsoft.EntityFrameworkCore;
using ProibidoEntrada.Domain;

namespace ProibidoEntrada.Application;

public sealed record ResultadoExecucaoDto(StatusCaso StatusCaso, string Mensagem, Guid? DefeitoCriadoId);

/// <summary>
/// As regras do agente de QA da Esteira, escritas no código:
/// - Reprovado não é Defeito: a falha passa por 3 execuções de triagem. Só 3 falhas em 3 viram rascunho de Defeito.
/// - Achado da exploração vira rascunho direto, para o QA conferir.
/// - Rascunho só vira Defeito aberto com o clique do QA.
/// - Defeito só fecha com reteste CORRIGIDO em 3 de 3.
/// - Só caso aprovado, sem Defeito aberto, entra na regressão.
/// </summary>
public sealed class CicloQa(IAppDb db, IUsuarioAtual usuario, TimeProvider relogio, ServicoEntregas? entregas = null)
{
    public const int ExecucoesTriagem = 3;
    public const int ExecucoesReteste = 3;

    static readonly StatusDefeito[] EmAberto = [StatusDefeito.Rascunho, StatusDefeito.Aberto, StatusDefeito.CorrigidoPeloDev];

    DateTimeOffset Agora => relogio.GetUtcNow();

    Guid QuemEsta => usuario.Id ?? throw new SemPermissaoException("Sem usuário identificado.");

    void Exige(params Papel[] papeis)
    {
        if (usuario.Papel is not { } p || (p != Papel.Dono && !papeis.Contains(p)))
            throw new SemPermissaoException("Seu papel não permite esta ação.");
    }

    async Task<CasoTeste> CarregarCaso(Guid casoId, CancellationToken ct) =>
        await db.Casos.Include(c => c.Execucoes).FirstOrDefaultAsync(c => c.Id == casoId, ct)
        ?? throw new NaoEncontradoException("Caso de teste não encontrado.");

    public async Task<ResultadoExecucaoDto> RegistrarExecucao(
        Guid casoId, TipoExecucao tipo, ResultadoExecucao resultado, string? observacao, string? evidencia, CancellationToken ct)
    {
        Exige(Papel.Qa);
        var caso = await CarregarCaso(casoId, ct);
        var exec = new Execucao
        {
            CasoId = caso.Id,
            Tipo = tipo,
            Resultado = resultado,
            Observacao = observacao,
            Evidencia = evidencia,
            ExecutadaPor = QuemEsta,
            Em = Agora,
        };

        var r = tipo switch
        {
            TipoExecucao.Normal => Normal(caso, exec),
            TipoExecucao.Triagem => await Triagem(caso, exec, ct),
            TipoExecucao.Reteste => await Reteste(caso, exec, ct),
            _ => throw new RegraVioladaException("Tipo de execução inválido."),
        };
        db.Execucoes.Add(exec);
        await db.SaveChangesAsync(ct);
        // Reprovação do QA conta como volta da tarefa (código da história = número da tarefa na branch).
        if (tipo == TipoExecucao.Normal && resultado == ResultadoExecucao.Falhou && entregas is not null)
        {
            var codigo = await db.Historias.Where(h => h.Id == caso.HistoriaId).Select(h => h.Codigo).FirstAsync(ct);
            await entregas.DepoisDaReprovacao(codigo, ct);
        }
        return r;
    }

    static ResultadoExecucaoDto Normal(CasoTeste caso, Execucao exec)
    {
        caso.Status = exec.Resultado switch
        {
            ResultadoExecucao.Passou => StatusCaso.Aprovado,
            ResultadoExecucao.Bloqueado => StatusCaso.Bloqueado,
            _ => StatusCaso.Reprovado,
        };
        var msg = exec.Resultado switch
        {
            ResultadoExecucao.Passou => "Caso aprovado.",
            ResultadoExecucao.Bloqueado => "Caso bloqueado: falta conta, dado de teste ou critério verificável.",
            _ => $"Caso reprovado. Reprovado ainda não é Defeito: rode a triagem ({ExecucoesTriagem} execuções).",
        };
        return new ResultadoExecucaoDto(caso.Status, msg, null);
    }

    /// <summary>Execuções de triagem depois da última execução normal.</summary>
    static List<Execucao> TriagemAtual(CasoTeste caso)
    {
        var ultimaNormal = caso.Execucoes.Where(e => e.Tipo == TipoExecucao.Normal).MaxBy(e => e.Em);
        if (ultimaNormal is null)
            return [];
        return caso.Execucoes.Where(e => e.Tipo == TipoExecucao.Triagem && e.Em >= ultimaNormal.Em).ToList();
    }

    async Task<ResultadoExecucaoDto> Triagem(CasoTeste caso, Execucao exec, CancellationToken ct)
    {
        var ultimaNormal = caso.Execucoes.Where(e => e.Tipo == TipoExecucao.Normal).MaxBy(e => e.Em);
        if (ultimaNormal?.Resultado != ResultadoExecucao.Falhou)
            throw new RegraVioladaException("Triagem só depois de uma execução normal que falhou.");

        var triagem = TriagemAtual(caso);
        if (triagem.Count >= ExecucoesTriagem)
            throw new RegraVioladaException("A triagem deste caso já tem 3 execuções. Rode o caso de novo para abrir outra.");

        triagem.Add(exec);
        if (triagem.Count < ExecucoesTriagem)
            return new ResultadoExecucaoDto(caso.Status, $"Triagem {triagem.Count} de {ExecucoesTriagem} registrada.", null);

        if (triagem.Any(e => e.Resultado == ResultadoExecucao.Passou))
        {
            caso.Status = StatusCaso.FalhaDoTeste;
            return new ResultadoExecucaoDto(caso.Status,
                "Triagem concluída: o caso passou em pelo menos uma execução. É falha do próprio teste ou instabilidade, sem Defeito.", null);
        }
        if (triagem.Any(e => e.Resultado == ResultadoExecucao.Bloqueado))
        {
            caso.Status = StatusCaso.Bloqueado;
            return new ResultadoExecucaoDto(caso.Status, "Triagem concluída com bloqueio: sem Defeito.", null);
        }

        caso.Status = StatusCaso.Reprovado;
        var jaTem = await db.Defeitos.AnyAsync(d => d.CasoId == caso.Id && EmAberto.Contains(d.Status), ct);
        if (jaTem)
            return new ResultadoExecucaoDto(caso.Status, "Falhou 3 de 3, mas este caso já tem Defeito em andamento.", null);

        var defeito = new Defeito
        {
            HistoriaId = caso.HistoriaId,
            CasoId = caso.Id,
            Titulo = $"Falha: {caso.Titulo}",
            Descricao = $"Falhou em {ExecucoesTriagem} de {ExecucoesTriagem} execuções de triagem.\n" +
                        string.Join("\n", triagem.Select(e => $"- {e.Observacao}").Where(l => l.Length > 2)),
            Status = StatusDefeito.Rascunho,
            CriadoEm = Agora,
        };
        db.Defeitos.Add(defeito);
        return new ResultadoExecucaoDto(caso.Status,
            "Falhou 3 de 3: rascunho de Defeito criado. Confira e clique em Publicar.", defeito.Id);
    }

    async Task<ResultadoExecucaoDto> Reteste(CasoTeste caso, Execucao exec, CancellationToken ct)
    {
        var defeito = await db.Defeitos.FirstOrDefaultAsync(
            d => d.CasoId == caso.Id && d.Status == StatusDefeito.CorrigidoPeloDev, ct)
            ?? throw new RegraVioladaException("Reteste só para caso com Defeito marcado como corrigido pelo desenvolvedor.");

        if (exec.Resultado != ResultadoExecucao.Passou)
        {
            defeito.Status = StatusDefeito.Aberto;
            defeito.CorrigidoEm = null;
            caso.Status = StatusCaso.Reprovado;
            return new ResultadoExecucaoDto(caso.Status, "Reteste não passou: o Defeito voltou para Aberto.", null);
        }

        var seguidos = RetestesSeguidos(caso, defeito) + 1;
        var msg = seguidos >= ExecucoesReteste
            ? $"CORRIGIDO {ExecucoesReteste} de {ExecucoesReteste}: o QA já pode fechar o Defeito."
            : $"Reteste {seguidos} de {ExecucoesReteste} passou.";
        return new ResultadoExecucaoDto(caso.Status, msg, null);
    }

    static int RetestesSeguidos(CasoTeste caso, Defeito defeito) =>
        caso.Execucoes
            .Where(e => e.Tipo == TipoExecucao.Reteste && defeito.CorrigidoEm is { } c && e.Em >= c)
            .OrderByDescending(e => e.Em)
            .TakeWhile(e => e.Resultado == ResultadoExecucao.Passou)
            .Count();

    async Task<Defeito> CarregarDefeito(Guid id, CancellationToken ct) =>
        await db.Defeitos.FirstOrDefaultAsync(d => d.Id == id, ct)
        ?? throw new NaoEncontradoException("Defeito não encontrado.");

    public async Task<Defeito> RascunhoDaExploracao(Guid historiaId, string titulo, string? descricao, Severidade severidade, CancellationToken ct)
    {
        Exige(Papel.Qa);
        if (!await db.Historias.AnyAsync(h => h.Id == historiaId, ct))
            throw new NaoEncontradoException("História não encontrada.");
        var d = new Defeito
        {
            HistoriaId = historiaId,
            DaExploracao = true,
            Titulo = titulo.Trim(),
            Descricao = descricao,
            Severidade = severidade,
            CriadoEm = Agora,
        };
        db.Defeitos.Add(d);
        await db.SaveChangesAsync(ct);
        return d;
    }

    /// <summary>O clique do QA: sem ele, rascunho não vira Defeito para o time.</summary>
    public async Task<Defeito> Publicar(Guid id, CancellationToken ct)
    {
        Exige(Papel.Qa);
        var d = await CarregarDefeito(id, ct);
        if (d.Status != StatusDefeito.Rascunho)
            throw new RegraVioladaException("Só rascunho pode ser publicado.");
        d.Status = StatusDefeito.Aberto;
        d.PublicadoPor = QuemEsta;
        d.PublicadoEm = Agora;
        await db.SaveChangesAsync(ct);
        return d;
    }

    public async Task<Defeito> Descartar(Guid id, CancellationToken ct)
    {
        Exige(Papel.Qa);
        var d = await CarregarDefeito(id, ct);
        if (d.Status != StatusDefeito.Rascunho)
            throw new RegraVioladaException("Só rascunho pode ser descartado.");
        d.Status = StatusDefeito.Descartado;
        await db.SaveChangesAsync(ct);
        return d;
    }

    public async Task<Defeito> VincularCaso(Guid id, Guid casoId, CancellationToken ct)
    {
        Exige(Papel.Qa);
        var d = await CarregarDefeito(id, ct);
        var caso = await CarregarCaso(casoId, ct);
        if (caso.HistoriaId != d.HistoriaId)
            throw new RegraVioladaException("O caso precisa ser da mesma história do Defeito.");
        d.CasoId = caso.Id;
        await db.SaveChangesAsync(ct);
        return d;
    }

    public async Task<Defeito> MarcarCorrigido(Guid id, CancellationToken ct)
    {
        Exige(Papel.Dev);
        var d = await CarregarDefeito(id, ct);
        if (d.Status != StatusDefeito.Aberto)
            throw new RegraVioladaException("Só Defeito aberto pode ser marcado como corrigido.");
        d.Status = StatusDefeito.CorrigidoPeloDev;
        d.CorrigidoEm = Agora;
        await db.SaveChangesAsync(ct);
        return d;
    }

    public async Task<Defeito> Fechar(Guid id, CancellationToken ct)
    {
        Exige(Papel.Qa);
        var d = await CarregarDefeito(id, ct);
        if (d.Status != StatusDefeito.CorrigidoPeloDev)
            throw new RegraVioladaException("Só fecha Defeito que o desenvolvedor marcou como corrigido.");
        if (d.CasoId is not { } casoId)
            throw new RegraVioladaException("Vincule um caso que reproduz o Defeito para fazer o reteste.");

        var caso = await CarregarCaso(casoId, ct);
        var seguidos = RetestesSeguidos(caso, d);
        if (seguidos < ExecucoesReteste)
            throw new RegraVioladaException(
                $"Defeito só fecha com reteste CORRIGIDO em {ExecucoesReteste} de {ExecucoesReteste}. Hoje: {seguidos}.");

        d.Status = StatusDefeito.Fechado;
        d.FechadoEm = Agora;
        d.FechadoPor = QuemEsta;
        caso.Status = StatusCaso.Aprovado;
        await db.SaveChangesAsync(ct);
        return d;
    }

    public async Task<CasoTeste> PromoverRegressao(Guid casoId, CancellationToken ct)
    {
        Exige(Papel.Qa);
        var caso = await CarregarCaso(casoId, ct);
        if (caso.Status != StatusCaso.Aprovado)
            throw new RegraVioladaException("Só caso aprovado entra na regressão.");
        if (await db.Defeitos.AnyAsync(d => d.CasoId == caso.Id && EmAberto.Contains(d.Status), ct))
            throw new RegraVioladaException("O caso tem Defeito em andamento.");
        caso.NaRegressao = true;
        await db.SaveChangesAsync(ct);
        return caso;
    }
}
