namespace ProibidoEntrada.Esteira;

/// <summary>Um pedido de entrada (PR/MR) num ambiente.</summary>
public sealed record PedidoPromocao
{
    public required string Origem { get; init; }
    public required string Destino { get; init; }
    /// <summary>Commit da ponta da origem (não o merge de teste que algumas plataformas criam).</summary>
    public required string ShaOrigem { get; init; }
    /// <summary>Ambientes do mais baixo para o mais alto. Padrão: dev, hml, main.</summary>
    public IReadOnlyList<string> Ambientes { get; init; } = ["dev", "hml", "main"];
    /// <summary>Prefixo das branches remotas no clone da pipeline.</summary>
    public string Remoto { get; init; } = "origin";
}

public enum Veredito { Livre, Promocao, Retorno, CriadaDoAmbiente, HistoricoDivergente, PulandoAmbiente }

public sealed record ResultadoPromocao(Veredito Veredito, string Mensagem, string? Correcao = null, IReadOnlyList<string>? Commits = null)
{
    public bool Aprovado => Veredito is Veredito.Livre or Veredito.Promocao or Veredito.Retorno or Veredito.CriadaDoAmbiente;

    public string Titulo => Veredito switch
    {
        Veredito.HistoricoDivergente => "Histórico divergente",
        Veredito.PulandoAmbiente => "Pulando ambiente",
        _ => "Promoção ok",
    };
}

/// <summary>
/// Regra de entrada nos ambientes. Criar branch é livre; o que se confere é o PR para um ambiente acima do primeiro:
/// <list type="bullet">
/// <item>retorno do ambiente de cima (hotfix voltando): livre;</item>
/// <item>a origem precisa ter tudo o que o destino já tem (senão: histórico divergente);</item>
/// <item>promoção do ambiente de baixo: ok;</item>
/// <item>qualquer outra branch (hotfix) não pode levar trabalho de ambiente de baixo ainda não promovido (senão: pulando ambiente).</item>
/// </list>
/// Merge commits das próprias promoções não contam: só commits com conteúdo.
/// </summary>
public static class Promocao
{
    public static ResultadoPromocao Conferir(PedidoPromocao p, IHistorico h)
    {
        var amb = p.Ambientes;
        var i = IndiceDe(amb, p.Destino);
        if (i <= 0)
            return new(Veredito.Livre, $"PR para '{p.Destino}': livre (conflito comum a plataforma já mostra).");

        var abaixo = amb[i - 1];
        var acima = i + 1 < amb.Count ? amb[i + 1] : null;
        string R(string b) => $"{p.Remoto}/{b}";

        if (acima is not null && Igual(p.Origem, acima))
            return new(Veredito.Retorno, $"Retorno de '{acima}' para '{p.Destino}': ok.");

        var faltam = h.Faltando(p.ShaOrigem, R(p.Destino));
        if (faltam.Count > 0)
            return new(Veredito.HistoricoDivergente,
                $"'{p.Destino}' tem commits que '{p.Origem}' não tem (hotfix ou merge que não voltou). Traga '{p.Destino}' para '{p.Origem}' antes.",
                $"git switch {p.Origem} && git pull && git merge {R(p.Destino)} && git push",
                faltam.Take(20).ToList());

        if (Igual(p.Origem, abaixo))
            return new(Veredito.Promocao, $"Promoção {abaixo} → {p.Destino}: ok.");

        for (var k = 0; k < i; k++)
        {
            var baseComum = h.MergeBase(p.ShaOrigem, R(amb[k]));
            var levando = h.Faltando(R(p.Destino), baseComum);
            if (levando.Count > 0)
                return new(Veredito.PulandoAmbiente,
                    $"'{p.Origem}' carrega commits de '{amb[k]}' que ainda não passaram por '{p.Destino}'. Crie a branch a partir de '{p.Destino}' ou siga a promoção {string.Join(" → ", amb)}.",
                    $"git switch -c {p.Origem}-{p.Destino} {R(p.Destino)} && git cherry-pick <seus commits>",
                    levando.Take(20).ToList());
        }
        return new(Veredito.CriadaDoAmbiente, $"Branch '{p.Origem}' criada a partir de '{p.Destino}': ok.");
    }

    static int IndiceDe(IReadOnlyList<string> amb, string b)
    {
        for (var i = 0; i < amb.Count; i++)
            if (Igual(amb[i], b))
                return i;
        return -1;
    }

    static bool Igual(string a, string b) => string.Equals(a, b, StringComparison.Ordinal);
}
