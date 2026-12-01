using ProibidoEntrada.Domain;

namespace ProibidoEntrada.Contratos;

/// <summary>Códigos de regra que o agente manda. A explicação de cada um mora no catálogo do painel.</summary>
public static class Codigos
{
    /// <summary>Rótulo dos containers do próprio agente. O painel só confia nele junto com a imagem certa e montagem somente leitura.</summary>
    public const string RotuloPapel = "br.com.velososolution.proibido-entrada.papel";

    public static string DoScanner(RegraSeguranca r) => r switch
    {
        RegraSeguranca.Segredo => "COD-SEGREDO",
        RegraSeguranca.ArquivoSensivel => "COD-ARQUIVO-SENSIVEL",
        RegraSeguranca.DadoPessoalEmLog => "COD-DADO-PESSOAL-LOG",
        RegraSeguranca.SqliteProibido => "COD-SQLITE",
        RegraSeguranca.Dependencia => "COD-DEPENDENCIA",
        _ => "COD-" + r.ToString().ToUpperInvariant(),
    };
}
