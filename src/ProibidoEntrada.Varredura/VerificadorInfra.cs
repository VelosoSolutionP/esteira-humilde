using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using ProibidoEntrada.Contratos;
using ProibidoEntrada.Domain;

namespace ProibidoEntrada.Varredura;

/// <summary>
/// Infraestrutura escrita em arquivo: Dockerfile, docker-compose e pipelines (GitHub, GitLab, Azure, Bitbucket).
/// Leitura linha a linha, sem executar nada. O código de cada achado aponta para o catálogo do painel.
/// </summary>
public static partial class VerificadorInfra
{
    public static readonly string[] ArquivosDePipeline =
        [".gitlab-ci.yml", "azure-pipelines.yml", "bitbucket-pipelines.yml", "Jenkinsfile"];

    public static bool EhPipeline(string rel) =>
        ArquivosDePipeline.Contains(Path.GetFileName(rel), StringComparer.Ordinal)
        || (rel.StartsWith(".github/workflows/", StringComparison.Ordinal) && (rel.EndsWith(".yml", StringComparison.Ordinal) || rel.EndsWith(".yaml", StringComparison.Ordinal)));

    public static bool EhDockerfile(string rel)
    {
        var n = Path.GetFileName(rel);
        return n.StartsWith("Dockerfile", StringComparison.Ordinal) || n.EndsWith(".dockerfile", StringComparison.OrdinalIgnoreCase)
            || n.StartsWith("Containerfile", StringComparison.Ordinal);
    }

    public static bool EhCompose(string rel)
    {
        var n = Path.GetFileName(rel).ToLowerInvariant();
        return (n.StartsWith("docker-compose") || n.StartsWith("compose")) && (n.EndsWith(".yml") || n.EndsWith(".yaml"));
    }

    /// <summary>A stack do repositório, pela lista de arquivos. Serve ao gerador de esteira (fase 3).</summary>
    public static List<string> Stack(IReadOnlyList<string> arquivos, Func<string, string?> ler)
    {
        var s = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var rel in arquivos)
        {
            var n = Path.GetFileName(rel);
            if (n.EndsWith(".csproj", StringComparison.Ordinal) || n.EndsWith(".sln", StringComparison.Ordinal) || n.EndsWith(".slnx", StringComparison.Ordinal)) s.Add(".NET");
            else if (n == "package.json" && !rel.Contains("node_modules/")) s.Add("Node");
            else if (n is "requirements.txt" or "pyproject.toml" or "Pipfile") s.Add("Python");
            else if (n == "go.mod") s.Add("Go");
            else if (n is "pom.xml" or "build.gradle" or "build.gradle.kts") s.Add("Java");
            else if (n == "composer.json") s.Add("PHP");
            else if (n.EndsWith(".tf", StringComparison.Ordinal)) s.Add("Terraform");
            else if (n is "Chart.yaml") s.Add("Helm");
            if (EhDockerfile(rel)) s.Add("Docker");
            if (EhCompose(rel)) s.Add("Compose");
        }
        if (s.Contains("Node") && arquivos.Where(r => Path.GetFileName(r) == "package.json").Take(20)
                .Any(r => ler(r)?.Contains("\"next\"", StringComparison.Ordinal) == true))
            s.Add("Next.js");
        return [.. s];
    }

    public static List<AchadoRepositorio> Verificar(string rel, string[] linhas)
    {
        var saida = new List<AchadoRepositorio>();
        if (EhDockerfile(rel)) Dockerfile(rel, linhas, saida);
        if (EhCompose(rel)) Compose(rel, linhas, saida);
        if (EhPipeline(rel)) Pipeline(rel, linhas, saida);
        return saida;
    }

    // ---------- Dockerfile ----------

    [GeneratedRegex(@"^\s*FROM\s+(--platform=\S+\s+)?(?<img>\S+)(\s+AS\s+(?<nome>\S+))?", RegexOptions.IgnoreCase)]
    private static partial Regex From();

    [GeneratedRegex(@"^\s*USER\s+(?<u>\S+)", RegexOptions.IgnoreCase)]
    private static partial Regex User();

    [GeneratedRegex(@"^\s*ADD\s+(--\S+\s+)*https?://", RegexOptions.IgnoreCase)]
    private static partial Regex AddUrl();

    [GeneratedRegex(@"^\s*(ENV|ARG)\s+(?<nome>[A-Za-z_][A-Za-z0-9_]*)\s*[= ]\s*(?<valor>\S.*)$", RegexOptions.IgnoreCase)]
    private static partial Regex EnvArg();

    [GeneratedRegex(@"(?i)(PASS(WORD)?|SENHA|SECRET|TOKEN|API_?KEY|PRIVATE_?KEY|CREDENTIAL|PWD)")]
    private static partial Regex NomeDeSegredo();

    static void Dockerfile(string rel, string[] linhas, List<AchadoRepositorio> saida)
    {
        var estagios = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        int? ultimoFrom = null;
        string? usuarioFinal = null;
        for (var i = 0; i < linhas.Length; i++)
        {
            var l = linhas[i];
            var f = From().Match(l);
            if (f.Success)
            {
                ultimoFrom = i;
                usuarioFinal = null;
                var img = f.Groups["img"].Value;
                if (!estagios.Contains(img) && img != "scratch" && !img.Contains('$') && ImagemSemVersao(img))
                    saida.Add(Novo("DOCKERFILE-SEM-VERSAO", Severidade.Baixa, rel, i + 1, l.Trim(), $"FROM {img} sem versão fixa."));
                if (f.Groups["nome"].Success)
                    estagios.Add(f.Groups["nome"].Value);
                continue;
            }
            var u = User().Match(l);
            if (u.Success)
                usuarioFinal = u.Groups["u"].Value;
            if (AddUrl().IsMatch(l))
                saida.Add(Novo("DOCKERFILE-ADD-URL", Severidade.Media, rel, i + 1, l.Trim(), "ADD baixando da internet sem conferir o hash."));
            var e = EnvArg().Match(l);
            if (e.Success && NomeDeSegredo().IsMatch(e.Groups["nome"].Value))
            {
                var valor = e.Groups["valor"].Value.Trim().Trim('"', '\'');
                if (valor.Length >= 4 && !valor.StartsWith('$') && !valor.Contains("/run/secrets", StringComparison.Ordinal))
                    saida.Add(Novo("DOCKERFILE-SEGREDO", Severidade.Alta, rel, i + 1,
                        $"{e.Groups[1].Value} {e.Groups["nome"].Value}=••••••••", $"{e.Groups["nome"].Value} gravado na imagem."));
            }
        }
        if (ultimoFrom is { } uf && (usuarioFinal is null || usuarioFinal is "root" or "0" or "0:0"))
            saida.Add(Novo("DOCKERFILE-ROOT", Severidade.Media, rel, uf + 1, linhas[uf].Trim(),
                usuarioFinal is null ? "O estágio final não declara USER." : $"USER {usuarioFinal}."));
    }

    static bool ImagemSemVersao(string img)
    {
        if (img.Contains('@'))
            return false;
        var ultimo = img[(img.LastIndexOf('/') + 1)..];
        return !ultimo.Contains(':') || ultimo.EndsWith(":latest", StringComparison.Ordinal);
    }

    // ---------- docker-compose ----------

    [GeneratedRegex(@"^\s*privileged\s*:\s*true\b", RegexOptions.IgnoreCase)]
    private static partial Regex Privileged();

    [GeneratedRegex(@"docker\.sock")]
    private static partial Regex DockerSock();

    /// <summary>- "5432:5432", - 8080:80, - "8080:80/tcp" (sem IP na frente = todas as interfaces).</summary>
    [GeneratedRegex(@"^\s*-\s*[""']?(?<host>\d{1,5}):(?<cont>\d{1,5})(/(tcp|udp))?[""']?\s*(#.*)?$")]
    private static partial Regex PortaSemIp();

    static void Compose(string rel, string[] linhas, List<AchadoRepositorio> saida)
    {
        for (var i = 0; i < linhas.Length; i++)
        {
            var l = linhas[i];
            if (l.TrimStart().StartsWith('#'))
                continue;
            if (Privileged().IsMatch(l))
                saida.Add(Novo("COMPOSE-PRIVILEGIADO", Severidade.Critica, rel, i + 1, l.Trim(), "privileged: true."));
            if (DockerSock().IsMatch(l) && l.Contains(':'))
                saida.Add(Novo("COMPOSE-DOCKER-SOCK", Severidade.Critica, rel, i + 1, l.Trim(), "Monta o socket do Docker."));
            var p = PortaSemIp().Match(l);
            if (p.Success)
                saida.Add(Novo("COMPOSE-PORTA-ABERTA", Severidade.Media, rel, i + 1, l.Trim(),
                    $"Porta {p.Groups["host"].Value} publicada em todas as interfaces."));
        }
    }

    // ---------- Pipelines ----------

    [GeneratedRegex(@"(curl|wget)\b[^|#]*\|\s*(sudo\s+)?(ba|z)?sh\b")]
    private static partial Regex CurlBash();

    [GeneratedRegex(@"^\s*-?\s*uses\s*:\s*[""']?(?<dono>[A-Za-z0-9_.\-]+)/(?<acao>[^@\s""']+)@(?<ref>[^\s""'#]+)")]
    private static partial Regex Uses();

    [GeneratedRegex(@"^[0-9a-f]{40}$")]
    private static partial Regex Sha();

    static void Pipeline(string rel, string[] linhas, List<AchadoRepositorio> saida)
    {
        var github = rel.StartsWith(".github/workflows/", StringComparison.Ordinal);
        var temPermissoes = false;
        for (var i = 0; i < linhas.Length; i++)
        {
            var l = linhas[i];
            if (l.TrimStart().StartsWith('#'))
                continue;
            if (CurlBash().IsMatch(l))
                saida.Add(Novo("CI-CURL-BASH", Severidade.Alta, rel, i + 1, Recortar(l), "Script baixado e executado direto."));
            if (!github)
                continue;
            if (Regex.IsMatch(l, @"^\s*permissions\s*:"))
                temPermissoes = true;
            if (Regex.IsMatch(l, @"\bpull_request_target\b"))
                saida.Add(Novo("CI-PR-TARGET", Severidade.Alta, rel, i + 1, l.Trim(), "Gatilho pull_request_target."));
            var u = Uses().Match(l);
            // actions/* e github/* são do próprio GitHub; o risco maior está em ação de terceiro.
            if (u.Success && u.Groups["dono"].Value is not ("actions" or "github") && !Sha().IsMatch(u.Groups["ref"].Value))
                saida.Add(Novo("CI-ACAO-SEM-FIXAR", Severidade.Media, rel, i + 1, l.Trim(),
                    $"{u.Groups["dono"].Value}/{u.Groups["acao"].Value}@{u.Groups["ref"].Value} não está fixada por SHA."));
        }
        if (github && !temPermissoes)
            saida.Add(Novo("CI-SEM-PERMISSOES", Severidade.Baixa, rel, null, "", "O workflow não declara permissions:."));
    }

    static string Recortar(string s)
    {
        s = s.Trim();
        return s.Length > 240 ? s[..240] + "…" : s;
    }

    public static AchadoRepositorio Novo(string codigo, Severidade sev, string arquivo, int? linha, string trecho, string detalhe)
    {
        var digital = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(
            $"{codigo}|{arquivo}|{Regex.Replace(trecho, @"\s+", " ").Trim()}")));
        return new AchadoRepositorio(codigo, sev, arquivo, linha, trecho, detalhe, digital);
    }
}
