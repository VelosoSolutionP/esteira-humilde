using ProibidoEntrada.Domain;

namespace ProibidoEntrada.Varredura;

/// <summary>Achado como sai do scanner, antes de ganhar tenant e verificação.</summary>
public sealed record AchadoBruto(
    RegraSeguranca Regra,
    Severidade Severidade,
    string Arquivo,
    int? Linha,
    string Trecho,
    string Descricao,
    bool TemCorrecao,
    string ImpressaoDigital);

public sealed record ResultadoVarredura(int ArquivosLidos, IReadOnlyList<AchadoBruto> Achados);

/// <summary>Varredura determinística: sem modelo de linguagem, o mesmo código dá sempre o mesmo resultado.</summary>
public interface IScannerSeguranca
{
    Task<ResultadoVarredura> VarrerAsync(string caminho, CancellationToken ct);
}

/// <summary>Pasta fora da raiz permitida ou inexistente.</summary>
public sealed class CaminhoInvalidoException(string mensagem) : Exception(mensagem);
