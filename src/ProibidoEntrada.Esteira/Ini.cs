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

    public void Gravar(string secao, string chave, string valor) => Secao(secao)[chave] = valor;

    public string ParaTexto()
    {
        var sb = new System.Text.StringBuilder();
        foreach (var (nome, chaves) in secoes)
        {
            if (chaves.Count == 0)
                continue;
            if (nome.Length > 0)
                sb.Append('[').Append(nome).Append("]\n");
            foreach (var (k, v) in chaves)
                sb.Append(k).Append('=').Append(v).Append('\n');
            sb.Append('\n');
        }
        return sb.ToString();
    }

    Dictionary<string, string> Secao(string nome)
    {
        if (!secoes.TryGetValue(nome, out var s))
            secoes[nome] = s = new(StringComparer.OrdinalIgnoreCase);
        return s;
    }
}
