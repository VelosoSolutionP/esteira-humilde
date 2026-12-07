using Microsoft.EntityFrameworkCore;
using ProibidoEntrada.Domain;

namespace ProibidoEntrada.Application;

public sealed record ContagemSeveridade(int Criticos, int Altos, int Medios, int Baixos)
{
    public int Total => Criticos + Altos + Medios + Baixos;
}

public sealed record CategoriaSeguranca(Categoria Categoria, string Explicacao, ContagemSeveridade Riscos);

/// <summary>Um risco aberto agora, já com o que fazer (vem do catálogo).</summary>
public sealed record Prioridade(
    string Codigo, string Titulo, string ComoCorrigir, string Porque, Categoria Categoria, Severidade Severidade,
    string Ativo, string Detalhe, bool Novo, string Onde, Guid DescobertaId);

public sealed record CodigoSeguranca(
    int Repositorios, int Segredos, int ArquivosSensiveis, int DadosPessoaisEmLog, int Dependencias, int Outros,
    int Barrando, int SoObservando, int SemVerificacao);

public sealed record ExcecaoResumo(Guid Id, string Resumo, string Responsavel, string Chamado, DateOnly ValidaAte);

public sealed record ExcecoesSeguranca(int Ativas, int VencendoEm7Dias, int Vencidas, IReadOnlyList<ExcecaoResumo> Vencendo);

public sealed record ForaDoFluxo(string Repositorio, string Ambiente, string? Quem, int? Pr, DateTimeOffset Quando);

public sealed record EsteiraSeguranca(int ForaDoFluxo90Dias, IReadOnlyList<ForaDoFluxo> Ultimos);

public sealed record ResumoSeguranca(
    int? PiorNota, int Servidores, int ServidoresSemDescoberta, DateTimeOffset? DescobertaMaisAntiga,
    ContagemSeveridade Riscos, int Novos, int Resolvidos, IReadOnlyList<CategoriaSeguranca> Categorias,
    IReadOnlyList<Prioridade> Prioridades, CodigoSeguranca Codigo, ExcecoesSeguranca Excecoes, EsteiraSeguranca Esteira);

/// <summary>Tudo o que o painel sabe de segurança, num lugar só: servidores, código, exceções e a própria esteira.</summary>
public sealed class ServicoSeguranca(IAppDb db, TimeProvider relogio)
{
    public const int MaxPrioridades = 15;

    static readonly Dictionary<Categoria, string> Explicacoes = new()
    {
        [Categoria.Invasao] = "Alguém de fora entrar: porta exposta, SSH fraco, container com poder demais.",
        [Categoria.Queda] = "O serviço parar: sem healthcheck, sem reinício, disco cheio, certificado vencendo.",
        [Categoria.Vazamento] = "Dado sair: segredo no código, repositório público, variável sensível exposta.",
        [Categoria.Perda] = "Dado sumir: sem backup, branch sem proteção, force push liberado.",
    };

    public async Task<ResumoSeguranca> Resumo(CancellationToken ct)
    {
        var agora = relogio.GetUtcNow();
        var hoje = DateOnly.FromDateTime(agora.UtcDateTime);

        // ---------- Servidores: a última descoberta de cada agente ativo ----------
        var agentes = await db.Agentes.Where(a => !a.Revogado).Select(a => new { a.Id, a.Nome, a.Host }).ToListAsync(ct);
        var ids = agentes.Select(a => a.Id).ToList();
        var ultimas = (await db.Descobertas.Where(d => ids.Contains(d.AgenteId))
                .Select(d => new { d.Id, d.AgenteId, d.RecebidaEm, d.Nota, d.Resolvidos }).ToListAsync(ct))
            .GroupBy(d => d.AgenteId).Select(g => g.MaxBy(d => d.RecebidaEm)!).ToList();
        var idsUltimas = ultimas.Select(d => d.Id).ToList();
        var riscos = await db.Riscos.Where(r => idsUltimas.Contains(r.DescobertaId)).AsNoTracking().ToListAsync(ct);

        ContagemSeveridade Contar(IEnumerable<Risco> rs)
        {
            var l = rs.ToList();
            return new(l.Count(r => r.Severidade == Severidade.Critica), l.Count(r => r.Severidade == Severidade.Alta),
                l.Count(r => r.Severidade == Severidade.Media), l.Count(r => r.Severidade == Severidade.Baixa));
        }

        var onde = ultimas.ToDictionary(d => d.Id, d => agentes.First(a => a.Id == d.AgenteId).Nome);
        var prioridades = riscos
            .OrderByDescending(r => r.Severidade).ThenByDescending(r => r.Novo).ThenBy(r => r.Categoria).ThenBy(r => r.Codigo)
            .Take(MaxPrioridades)
            .Select(r =>
            {
                var regra = Catalogo.Regra(r.Codigo);
                return new Prioridade(r.Codigo, regra.Titulo, regra.ComoCorrigir, regra.Porque, r.Categoria, r.Severidade,
                    r.Ativo, r.Detalhe, r.Novo, onde[r.DescobertaId], r.DescobertaId);
            }).ToList();

        // ---------- Código: a última verificação concluída de cada repositório ----------
        var projetos = await db.Projetos.Select(p => new { p.Id, p.ModoPortao }).ToListAsync(ct);
        var verificacoes = (await db.Verificacoes.Where(v => v.Status == StatusVerificacao.Concluida)
                .Select(v => new { v.Id, v.ProjetoId, v.IniciadaEm }).ToListAsync(ct))
            .GroupBy(v => v.ProjetoId).Select(g => g.MaxBy(v => v.IniciadaEm)!).ToList();
        var idsVerif = verificacoes.Select(v => v.Id).ToList();
        var achados = await db.Achados.Where(a => idsVerif.Contains(a.VerificacaoId) && !a.CobertoPorExcecao)
            .Select(a => a.Regra).ToListAsync(ct);
        var codigo = new CodigoSeguranca(
            projetos.Count,
            achados.Count(r => r == RegraSeguranca.Segredo),
            achados.Count(r => r == RegraSeguranca.ArquivoSensivel),
            achados.Count(r => r == RegraSeguranca.DadoPessoalEmLog),
            achados.Count(r => r == RegraSeguranca.Dependencia),
            achados.Count(r => r is RegraSeguranca.SqliteProibido),
            projetos.Count(p => p.ModoPortao == ModoPortao.Barrar),
            projetos.Count(p => p.ModoPortao == ModoPortao.Observacao),
            projetos.Count(p => verificacoes.All(v => v.ProjetoId != p.Id)));

        // ---------- Exceções: o que foi deixado passar de propósito ----------
        var excecoes = await db.Excecoes.Where(e => !e.Revogada).AsNoTracking().ToListAsync(ct);
        var vencendo = excecoes.Where(e => e.ValidaAte >= hoje && e.ValidaAte <= hoje.AddDays(7)).OrderBy(e => e.ValidaAte).ToList();

        // ---------- Esteira: quem passou por cima do fluxo ----------
        var desde = agora.AddDays(-90);
        var fora = await db.EventosEntrega.Where(e => e.Excecao && e.Quando >= desde).OrderByDescending(e => e.Quando)
            .Select(e => new ForaDoFluxo(e.Repositorio, e.Ambiente, e.Quem, e.Pr, e.Quando)).ToListAsync(ct);

        return new ResumoSeguranca(
            ultimas.Count == 0 ? null : ultimas.Min(d => d.Nota),
            agentes.Count, agentes.Count - ultimas.Count,
            ultimas.Count == 0 ? null : ultimas.Min(d => d.RecebidaEm),
            Contar(riscos), riscos.Count(r => r.Novo), ultimas.Sum(d => d.Resolvidos),
            Enum.GetValues<Categoria>().Select(c => new CategoriaSeguranca(c, Explicacoes[c], Contar(riscos.Where(r => r.Categoria == c)))).ToList(),
            prioridades, codigo,
            new ExcecoesSeguranca(excecoes.Count(e => e.ValidaAte >= hoje), vencendo.Count, excecoes.Count(e => e.ValidaAte < hoje),
                vencendo.Select(e => new ExcecaoResumo(e.Id, e.Resumo, e.Responsavel, e.Chamado, e.ValidaAte)).ToList()),
            new EsteiraSeguranca(fora.Count, fora.Take(10).ToList()));
    }
}
