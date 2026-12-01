using System.Text.RegularExpressions;
using ProibidoEntrada.Contratos;
using ProibidoEntrada.Varredura;

namespace ProibidoEntrada.Agente.Coletores;

/// <summary>
/// Repositórios na pasta montada (somente leitura). O código não sai da máquina: só os achados,
/// com o segredo mascarado, e a lista de pipelines e de stack.
/// </summary>
public sealed partial class ColetorRepos(OpcoesAgente o, ScannerDeterministico scanner, ILogger<ColetorRepos> log)
{
    const int MaxRepos = 100;

    public async Task<List<InfoRepositorio>> Coletar(List<string> avisos, CancellationToken ct)
    {
        if (string.IsNullOrEmpty(o.Repos) || !Directory.Exists(o.Repos))
            return [];
        var saida = new List<InfoRepositorio>();
        var semPermissao = new List<string>();
        var repos = Encontrar(o.Repos, semPermissao).Take(MaxRepos + 1).ToList();
        if (repos.Count > MaxRepos)
            avisos.Add($"Mais de {MaxRepos} repositórios: só os {MaxRepos} primeiros foram lidos.");

        foreach (var dir in repos.Take(MaxRepos))
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                saida.Add(await Ler(dir, ct));
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // Um repositório com problema vira aviso; os outros seguem.
                log.LogWarning(ex, "Falha lendo {Repo}", dir);
                avisos.Add($"{Path.GetRelativePath(o.Repos, dir)}: não deu para ler ({ex.GetType().Name}: {ex.Message}).");
            }
        }
        foreach (var d in semPermissao.Take(20))
            avisos.Add($"{Path.GetRelativePath(o.Repos, d)}: sem permissão de leitura para o agente (ele roda sem root). Se é um repositório, libere leitura (chmod o+rx) ou rode o agente com o mesmo usuário dono da pasta.");
        return saida;
    }

    async Task<InfoRepositorio> Ler(string dir, CancellationToken ct)
    {
        var rel = Path.GetRelativePath(o.Repos!, dir);
        if (rel == ".") rel = Path.GetFileName(dir.TrimEnd('/'));
        log.LogInformation("Lendo repositório {Repo}", rel);

        var arquivos = await scanner.ListarArquivosAsync(dir, ct);
        var varredura = await scanner.VarrerAsync(dir, ct);
        var achados = varredura.Achados
            .Select(a => new AchadoRepositorio(Codigos.DoScanner(a.Regra), a.Severidade, a.Arquivo, a.Linha, a.Trecho, a.Descricao, a.ImpressaoDigital))
            .ToList();

        foreach (var f in arquivos.Where(f => VerificadorInfra.EhDockerfile(f) || VerificadorInfra.EhCompose(f) || VerificadorInfra.EhPipeline(f)))
        {
            var abs = Path.Combine(dir, f);
            if (!File.Exists(abs) || new FileInfo(abs).Length > 1_000_000)
                continue;
            achados.AddRange(VerificadorInfra.Verificar(f, await File.ReadAllLinesAsync(abs, ct)));
        }

        string? Ler(string r)
        {
            var abs = Path.Combine(dir, r);
            return File.Exists(abs) && new FileInfo(abs).Length < 1_000_000 ? File.ReadAllText(abs) : null;
        }

        var remoto = Remoto(dir);
        return new InfoRepositorio
        {
            Caminho = rel,
            Remoto = remoto,
            Provedor = Provedor(remoto),
            Pipelines = arquivos.Where(VerificadorInfra.EhPipeline).Order(StringComparer.Ordinal).ToList(),
            Stack = VerificadorInfra.Stack(arquivos, Ler),
            ArquivosLidos = varredura.ArquivosLidos,
            Achados = achados,
        };
    }

    /// <summary>Pastas com .git até 3 níveis abaixo da raiz. Não entra dentro de um repositório.</summary>
    static IEnumerable<string> Encontrar(string raiz, List<string> semPermissao)
    {
        var fila = new Queue<(string Dir, int Nivel)>([(raiz, 0)]);
        while (fila.Count > 0)
        {
            var (dir, nivel) = fila.Dequeue();
            if (Directory.Exists(Path.Combine(dir, ".git")) || File.Exists(Path.Combine(dir, ".git")))
            {
                yield return dir;
                continue;
            }
            if (nivel >= 3)
                continue;
            string[] subs;
            try { subs = Directory.GetDirectories(dir); }
            catch (UnauthorizedAccessException)
            {
                semPermissao.Add(dir);
                continue;
            }
            foreach (var s in subs.Order(StringComparer.Ordinal))
            {
                var n = Path.GetFileName(s);
                if (n.StartsWith('.') || n is "node_modules" or "bin" or "obj" or "vendor")
                    continue;
                fila.Enqueue((s, nivel + 1));
            }
        }
    }

    [GeneratedRegex(@"^\s*url\s*=\s*(?<u>\S+)", RegexOptions.Multiline)]
    private static partial Regex UrlRemoto();

    /// <summary>origin do .git/config, sem usuário e senha (https://token@host vira https://host).</summary>
    static string? Remoto(string dir)
    {
        var cfg = Path.Combine(dir, ".git", "config");
        if (!File.Exists(cfg))
            return null;
        var texto = File.ReadAllText(cfg);
        var i = texto.IndexOf("[remote \"origin\"]", StringComparison.Ordinal);
        var m = UrlRemoto().Match(i >= 0 ? texto[i..] : texto);
        if (!m.Success)
            return null;
        var u = m.Groups["u"].Value;
        return Regex.Replace(u, @"^(https?://)[^@/]+@", "$1");
    }

    static string? Provedor(string? remoto) => remoto switch
    {
        null => null,
        _ when remoto.Contains("github.com", StringComparison.OrdinalIgnoreCase) => "GitHub",
        _ when remoto.Contains("gitlab", StringComparison.OrdinalIgnoreCase) => "GitLab",
        _ when remoto.Contains("dev.azure.com", StringComparison.OrdinalIgnoreCase)
               || remoto.Contains("visualstudio.com", StringComparison.OrdinalIgnoreCase) => "Azure DevOps",
        _ when remoto.Contains("bitbucket", StringComparison.OrdinalIgnoreCase) => "Bitbucket",
        _ => "Outro",
    };
}
