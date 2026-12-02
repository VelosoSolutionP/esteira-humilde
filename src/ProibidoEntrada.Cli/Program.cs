using System.Text;
using System.Text.Json;
using ProibidoEntrada.Esteira;

// Códigos de saída: 0 aprovado, 1 barrado pela regra, 2 erro de uso ou de ambiente.
Console.OutputEncoding = Encoding.UTF8;
try
{
    return args switch
    {
        ["esteira", "conferir", .. var resto] => Conferir(Opcoes(resto)),
        ["versao" or "--version"] => Escrever(typeof(Promocao).Assembly.GetName().Version?.ToString(3) ?? "0.0.0", 0),
        [] or ["ajuda" or "--help" or "-h"] => Escrever(Ajuda, 0),
        _ => Escrever($"Comando desconhecido: {string.Join(' ', args)}\n\n{Ajuda}", 2),
    };
}
catch (ErroEsteira e)
{
    Console.Error.WriteLine($"pe: {e.Message}");
    return 2;
}

static int Conferir(Dictionary<string, string> o)
{
    var ini = Ini.LerArquivo(o.GetValueOrDefault("config") ?? "PE.ini");
    var ctx = ContextoCi.Detectar(Environment.GetEnvironmentVariable);
    var origem = o.GetValueOrDefault("origem") ?? ctx.Origem;
    var destino = o.GetValueOrDefault("destino") ?? ctx.Destino;
    var sha = o.GetValueOrDefault("sha") ?? ctx.ShaOrigem;
    var formato = o.GetValueOrDefault("formato") ?? "auto";
    if (formato == "auto")
        formato = ctx.Plataforma switch { Plataforma.GitHub => "github", Plataforma.GitLab => "gitlab", Plataforma.Azure => "azure", _ => "texto" };

    var manual = o.ContainsKey("origem") || o.ContainsKey("destino");
    if (!manual && !ctx.EhPedido)
        return Escrever("Não é PR/MR; nada a conferir.", 0);
    if (origem is null || destino is null)
        throw new ErroEsteira("Informe --origem e --destino (ou rode dentro de um PR/MR no GitHub, GitLab ou Azure).");

    var ambientes = (o.GetValueOrDefault("ambientes") ?? ini["Esteira", "Ambientes"] ?? "dev,hml,main")
        .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
    var pedido = new PedidoPromocao
    {
        Origem = origem, Destino = destino, ShaOrigem = sha ?? origem, Ambientes = ambientes,
        Remoto = o.GetValueOrDefault("remoto") ?? ini["Esteira", "Remoto"] ?? "origin",
    };
    var r = Promocao.Conferir(pedido, new HistoricoGit());
    Relatar(r, formato);
    return r.Aprovado ? 0 : 1;
}

static void Relatar(ResultadoPromocao r, string formato)
{
    if (formato == "json")
    {
        using var s = Console.OpenStandardOutput();
        using var w = new Utf8JsonWriter(s, new JsonWriterOptions { Indented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
        w.WriteStartObject();
        w.WriteBoolean("aprovado", r.Aprovado);
        w.WriteString("veredito", r.Veredito.ToString());
        w.WriteString("titulo", r.Titulo);
        w.WriteString("mensagem", r.Mensagem);
        if (r.Correcao is not null) w.WriteString("correcao", r.Correcao);
        w.WriteStartArray("commits");
        foreach (var c in r.Commits ?? []) w.WriteStringValue(c);
        w.WriteEndArray();
        w.WriteEndObject();
        w.Flush();
        Console.WriteLine();
        return;
    }
    if (r.Aprovado)
    {
        Console.WriteLine(r.Mensagem);
        return;
    }
    switch (formato)
    {
        case "github":
            Console.WriteLine($"::error title={r.Titulo}::{r.Mensagem}");
            if (Environment.GetEnvironmentVariable("GITHUB_STEP_SUMMARY") is { Length: > 0 } resumo)
                File.AppendAllText(resumo, Markdown(r));
            break;
        case "azure":
            Console.WriteLine($"##vso[task.logissue type=error]{r.Titulo}: {r.Mensagem}");
            break;
        case "gitlab":
            Console.WriteLine($"\e[31;1m✗ {r.Titulo}\e[0m");
            Console.WriteLine(r.Mensagem);
            break;
        default:
            Console.WriteLine($"✗ {r.Titulo}");
            Console.WriteLine(r.Mensagem);
            break;
    }
    if (r.Commits is { Count: > 0 })
    {
        Console.WriteLine();
        Console.WriteLine("Commits:");
        foreach (var c in r.Commits) Console.WriteLine($"  {c}");
    }
    if (r.Correcao is not null)
    {
        Console.WriteLine();
        Console.WriteLine("Para corrigir:");
        Console.WriteLine($"  {r.Correcao}");
    }
}

static string Markdown(ResultadoPromocao r)
{
    var sb = new StringBuilder();
    sb.AppendLine($"### ❌ {r.Titulo}").AppendLine(r.Mensagem);
    if (r.Commits is { Count: > 0 })
        sb.AppendLine().AppendLine("```").AppendJoin('\n', r.Commits).AppendLine().AppendLine("```");
    if (r.Correcao is not null)
        sb.AppendLine().AppendLine("Para corrigir:").AppendLine("```bash").AppendLine(r.Correcao).AppendLine("```");
    return sb.ToString();
}

static Dictionary<string, string> Opcoes(string[] a)
{
    var o = new Dictionary<string, string>(StringComparer.Ordinal);
    for (var i = 0; i < a.Length; i++)
    {
        if (!a[i].StartsWith("--", StringComparison.Ordinal))
            throw new ErroEsteira($"Argumento inesperado: {a[i]}");
        var chave = a[i][2..];
        var eq = chave.IndexOf('=');
        if (eq > 0)
            o[chave[..eq]] = chave[(eq + 1)..];
        else if (i + 1 < a.Length)
            o[chave] = a[++i];
        else
            throw new ErroEsteira($"Falta o valor de --{chave}.");
    }
    return o;
}

static int Escrever(string texto, int codigo)
{
    (codigo == 2 ? Console.Error : Console.Out).WriteLine(texto);
    return codigo;
}

partial class Program
{
    const string Ajuda = """
        pe: componentes proibido-ENTRADA

        Uso:
          pe esteira conferir [opções]   confere um PR/MR antes de entrar num ambiente
          pe versao
          pe ajuda

        Opções de "esteira conferir" (dentro de um PR/MR no GitHub, GitLab ou Azure, todas são detectadas sozinhas):
          --origem <branch>        branch de origem
          --destino <branch>       ambiente de destino
          --sha <commit>           ponta da origem (padrão: a própria branch)
          --ambientes dev,hml,main ordem dos ambientes, do mais baixo para o mais alto
          --remoto origin          prefixo das branches remotas
          --formato auto|github|gitlab|azure|texto|json
          --config PE.ini          [Esteira] Ambientes=... Remoto=...

        Saída: 0 aprovado, 1 barrado, 2 erro.
        """;
}
