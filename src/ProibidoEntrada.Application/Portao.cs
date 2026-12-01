using ProibidoEntrada.Domain;

namespace ProibidoEntrada.Application;

public sealed record AvaliacaoPortao(ResultadoPortao Resultado, int BarrariaSeAtivo, int CobertosPorExcecao);

/// <summary>
/// Regra escrita do portão. As ferramentas só registram; quem decide barrar é esta regra:
/// achado crítico ou alto, sem exceção válida, barra. Em modo Observação nada barra,
/// mas o número "barraria se ativo" fica gravado para a direção decidir quando ligar.
/// </summary>
public static class Portao
{
    public static bool Barra(Severidade s) => s is Severidade.Critica or Severidade.Alta;

    public static AvaliacaoPortao Avaliar(
        ModoPortao modo,
        IEnumerable<Achado> achados,
        IEnumerable<Excecao> excecoes,
        DateOnly hoje)
    {
        var validas = excecoes.Where(e => e.ValeEm(hoje)).Select(e => e.ImpressaoDigital).ToHashSet();
        var barraria = 0;
        var cobertos = 0;
        foreach (var a in achados)
        {
            a.CobertoPorExcecao = validas.Contains(a.ImpressaoDigital);
            if (a.CobertoPorExcecao)
            {
                cobertos++;
                continue;
            }
            if (Barra(a.Severidade))
                barraria++;
        }

        var resultado = modo switch
        {
            ModoPortao.Observacao => ResultadoPortao.SoObservou,
            _ when barraria > 0 => ResultadoPortao.Barrou,
            _ => ResultadoPortao.Passou,
        };
        return new AvaliacaoPortao(resultado, barraria, cobertos);
    }
}
