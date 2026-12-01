using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using ProibidoEntrada.Domain;
using ProibidoEntrada.Varredura;

namespace ProibidoEntrada.Application;

/// <summary>Trava para não rodar duas verificações do mesmo projeto ao mesmo tempo (Redis em produção).</summary>
public interface ITrava
{
    Task<IAsyncDisposable?> TentarAsync(string chave, TimeSpan validade);
}

public sealed class ServicoVerificacao(
    IAppDb db, IUsuarioAtual usuario, IScannerSeguranca scanner, ITrava trava, TimeProvider relogio)
{
    public async Task<Verificacao> Executar(Guid projetoId, CancellationToken ct)
    {
        var projeto = await db.Projetos.FirstOrDefaultAsync(p => p.Id == projetoId, ct)
            ?? throw new NaoEncontradoException("Projeto não encontrado.");

        await using var lockDoProjeto = await trava.TentarAsync($"verificacao:{projeto.Id}", TimeSpan.FromMinutes(10))
            ?? throw new RegraVioladaException("Já existe uma verificação rodando para este projeto.");

        var v = new Verificacao
        {
            ProjetoId = projeto.Id,
            IniciadaPor = usuario.Id,
            IniciadaEm = relogio.GetUtcNow(),
            Status = StatusVerificacao.EmAndamento,
            ModoNaHora = projeto.ModoPortao,
        };
        db.Verificacoes.Add(v);
        await db.SaveChangesAsync(ct);

        try
        {
            var varredura = await scanner.VarrerAsync(projeto.CaminhoRepositorio, ct);
            v.ArquivosLidos = varredura.ArquivosLidos;
            foreach (var b in varredura.Achados)
            {
                var achado = new Achado
                {
                    VerificacaoId = v.Id,
                    Regra = b.Regra,
                    Severidade = b.Severidade,
                    Arquivo = b.Arquivo,
                    Linha = b.Linha,
                    Trecho = b.Trecho,
                    Descricao = b.Descricao,
                    TemCorrecao = b.TemCorrecao,
                    ImpressaoDigital = b.ImpressaoDigital,
                };
                db.Achados.Add(achado);
                // O EF já liga o achado à verificação no Add; não duplicar na lista (dobraria a contagem).
                if (!v.Achados.Contains(achado))
                    v.Achados.Add(achado);
            }

            var excecoes = await db.Excecoes.Where(e => e.ProjetoId == projeto.Id).ToListAsync(ct);
            var hoje = DateOnly.FromDateTime(relogio.GetUtcNow().UtcDateTime);
            var aval = Portao.Avaliar(projeto.ModoPortao, v.Achados, excecoes, hoje);

            v.Portao = aval.Resultado;
            v.BarrariaSeAtivo = aval.BarrariaSeAtivo;
            v.CobertosPorExcecao = aval.CobertosPorExcecao;
            v.Criticos = v.Achados.Count(a => a.Severidade == Severidade.Critica);
            v.Altos = v.Achados.Count(a => a.Severidade == Severidade.Alta);
            v.Medios = v.Achados.Count(a => a.Severidade == Severidade.Media);
            v.Baixos = v.Achados.Count(a => a.Severidade == Severidade.Baixa);
            v.HashEvidencia = HashDaEvidencia(v);
            v.Status = StatusVerificacao.Concluida;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            v.Status = StatusVerificacao.Falhou;
            v.Erro = ex.Message.Length > 500 ? ex.Message[..500] : ex.Message;
        }

        v.ConcluidaEm = relogio.GetUtcNow();
        await db.SaveChangesAsync(ct);
        return v;
    }

    /// <summary>Pacote de evidência em JSON canônico (ordem fixa) e o SHA-256 dele.</summary>
    public static string HashDaEvidencia(Verificacao v)
    {
        var itens = v.Achados
            .OrderBy(a => a.ImpressaoDigital, StringComparer.Ordinal)
            .ThenBy(a => a.Arquivo, StringComparer.Ordinal)
            .ThenBy(a => a.Linha)
            .Select(a => new { r = a.Regra.ToString(), s = a.Severidade.ToString(), a.Arquivo, a.Linha, a.Trecho, a.ImpressaoDigital });
        var json = JsonSerializer.Serialize(new { v.ProjetoId, v.ArquivosLidos, itens });
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(json)));
    }

    public async Task<bool> ConferirIntegridade(Guid verificacaoId, CancellationToken ct)
    {
        var v = await db.Verificacoes.Include(x => x.Achados).FirstOrDefaultAsync(x => x.Id == verificacaoId, ct)
            ?? throw new NaoEncontradoException("Verificação não encontrada.");
        return v.HashEvidencia == HashDaEvidencia(v);
    }
}
