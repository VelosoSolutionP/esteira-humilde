namespace ProibidoEntrada.Esteira;

/// <summary>
/// Configuração em PE.ini, no costume das bibliotecas ACBr: [Secao] e Chave=Valor. Comentário com ; ou #.
/// <code>
/// [Esteira]
/// Ambientes=dev,hml,main
/// Remoto=origin
/// </code>
/// </summary>
public sealed class Ini
{
    readonly Dictionary<string, Dictionary<string, string>> secoes = new(StringComparer.OrdinalIgnoreCase);

    public static Ini Ler(string texto)
    {
        var ini = new Ini();
        var atual = ini.Secao("");
        foreach (var bruta in texto.Split('\n'))
        {
            var l = bruta.Trim();
            if (l.Length == 0 || l[0] is ';' or '#')
                continue;
            if (l[0] == '[' && l[^1] == ']')
            {
                atual = ini.Secao(l[1..^1].Trim());
                continue;
            }
            var i = l.IndexOf('=');
            if (i > 0)
                atual[l[..i].Trim()] = l[(i + 1)..].Trim();
        }
        return ini;
    }

    public static Ini LerArquivo(string? caminho) => caminho is not null && File.Exists(caminho) ? Ler(File.ReadAllText(caminho)) : new Ini();

    public string? this[string secao, string chave] =>
        secoes.TryGetValue(secao, out var s) && s.TryGetValue(chave, out var v) && v.Length > 0 ? v : null;

    Dictionary<string, string> Secao(string nome)
    {
        if (!secoes.TryGetValue(nome, out var s))
            secoes[nome] = s = new(StringComparer.OrdinalIgnoreCase);
        return s;
    }
}
