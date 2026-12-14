using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;
using ProibidoEntrada.Domain;

namespace ProibidoEntrada.Varredura;

public sealed class OpcoesVarredura
{
    /// <summary>Raiz permitida: só pastas dentro dela podem ser lidas.</summary>
    public string RaizPermitida { get; set; } = "/home/veloso/Veloso";
    public int MaxArquivos { get; set; } = 30000;
    public long MaxBytesArquivo { get; set; } = 1_000_000;
    public bool ConsultarDependencias { get; set; } = true;
    /// <summary>Política da empresa: no ecossistema ZEST o SQLite é proibido. No cliente, só se ele ligar.</summary>
    public bool ProibirSqlite { get; set; } = true;
}

/// <summary>
/// Varredura sem modelo de linguagem. Lê o repositório em modo somente leitura e procura:
/// segredo no código, arquivo sensível versionado, dado pessoal em log, SQLite (proibido no ecossistema)
/// e dependências com vulnerabilidade conhecida (base pública OSV).
/// O segredo nunca sai daqui: o trecho gravado vem mascarado.
/// </summary>
public sealed partial class ScannerDeterministico(
    OpcoesVarredura opcoes, ConsultaOsv osv, ILogger<ScannerDeterministico> log) : IScannerSeguranca
{
    static readonly HashSet<string> PastasIgnoradas = new(StringComparer.OrdinalIgnoreCase)
    {
        ".git", "node_modules", "bin", "obj", ".next", "dist", "build", "out", "coverage", "vendor",
        ".venv", "venv", "__pycache__", "TestResults", ".turbo", ".cache", "tokens", "data",
    };

    static readonly HashSet<string> ExtensoesTexto = new(StringComparer.OrdinalIgnoreCase)
    {
        ".cs", ".csproj", ".props", ".targets", ".json", ".js", ".mjs", ".cjs", ".ts", ".tsx", ".jsx",
        ".py", ".go", ".java", ".kt", ".php", ".rb", ".yml", ".yaml", ".toml", ".ini", ".config", ".xml",
        ".env", ".sh", ".sql", ".prisma", ".md", ".txt", ".html", ".vue", ".svelte", ".properties", ".tf",
    };

    public async Task<ResultadoVarredura> VarrerAsync(string caminho, CancellationToken ct)
    {
        var raiz = ValidarCaminho(caminho);
        var arquivos = await ListarArquivos(raiz, ct);
        var achados = new List<AchadoBruto>();
        var lidos = 0;

        foreach (var rel in arquivos)
        {
            ct.ThrowIfCancellationRequested();
            var nome = Path.GetFileName(rel);
            var abs = Path.Combine(raiz, rel);

            if (EhArquivoSensivel(nome))
            {
                achados.Add(Novo(RegraSeguranca.ArquivoSensivel, Severidade.Critica, rel, null, nome,
                    "Arquivo de credencial dentro do repositório. Tire do repositório e troque a credencial.", true));
                continue;
            }

            var ext = Path.GetExtension(nome);
            if (!ExtensoesTexto.Contains(ext) && !nome.StartsWith(".env", StringComparison.OrdinalIgnoreCase))
                continue;

            FileInfo fi;
            try { fi = new FileInfo(abs); }
            catch { continue; }
            if (!fi.Exists || fi.Length > opcoes.MaxBytesArquivo)
                continue;

            string[] linhas;
            try { linhas = await File.ReadAllLinesAsync(abs, ct); }
            catch (IOException) { continue; }
            catch (UnauthorizedAccessException) { continue; }
            lidos++;

            var ehExemplo = rel.Contains("example", StringComparison.OrdinalIgnoreCase)
                || rel.Contains("sample", StringComparison.OrdinalIgnoreCase)
                || ext.Equals(".md", StringComparison.OrdinalIgnoreCase);
            var ehTeste = Regex.IsMatch(rel, @"(^|/)(tests?|__tests__|spec)(/|$)|\.(test|spec)\.", RegexOptions.IgnoreCase);

            for (var i = 0; i < linhas.Length; i++)
            {
                var l = linhas[i];
                if (l.Length > 2000)
                    continue;
                if (!ehExemplo)
                    VerSegredo(rel, i + 1, l, ehTeste, achados);
                if (!ehTeste)
                    VerDadoPessoalEmLog(rel, i + 1, l, achados);
                if (opcoes.ProibirSqlite)
                    VerSqlite(rel, nome, i + 1, l, achados);
            }
        }

        if (opcoes.ConsultarDependencias)
        {
            try
            {
                achados.AddRange(await osv.VerificarAsync(raiz, arquivos, ct));
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
            {
                log.LogWarning(ex, "Consulta de dependências indisponível; a verificação segue sem ela.");
            }
        }

        return new ResultadoVarredura(lidos, achados);
    }

    string ValidarCaminho(string caminho)
    {
        var raizPermitida = Path.GetFullPath(opcoes.RaizPermitida);
        var abs = Path.GetFullPath(caminho);
        // No Windows o caminho usa '\' e não diferencia maiúsculas; no Linux, diferencia.
        var comparacao = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        var raiz = Path.TrimEndingDirectorySeparator(raizPermitida);
        var dentro = abs.Equals(raiz, comparacao)
            || abs.StartsWith(raiz + Path.DirectorySeparatorChar, comparacao);
        if (!dentro)
            throw new CaminhoInvalidoException($"O caminho precisa estar dentro de {raizPermitida}.");
        if (!Directory.Exists(abs))
            throw new CaminhoInvalidoException("Pasta do repositório não encontrada.");
        return abs;
    }

    /// <summary>Com git, lê só o que está versionado ou novo (respeita o .gitignore). Sem git, percorre a pasta.</summary>
    public Task<List<string>> ListarArquivosAsync(string caminho, CancellationToken ct) => ListarArquivos(ValidarCaminho(caminho), ct);

    async Task<List<string>> ListarArquivos(string raiz, CancellationToken ct)
    {
        if (Directory.Exists(Path.Combine(raiz, ".git")) || File.Exists(Path.Combine(raiz, ".git")))
        {
            try
            {
                var psi = new ProcessStartInfo("git")
                {
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    UseShellExecute = false,
                };
                foreach (var a in new[] { "-c", "safe.directory=*", "-C", raiz, "ls-files", "-z", "-co", "--exclude-standard" })
                    psi.ArgumentList.Add(a);
                using var p = Process.Start(psi)!;
                var saida = await p.StandardOutput.ReadToEndAsync(ct);
                await p.WaitForExitAsync(ct);
                if (p.ExitCode == 0)
                {
                    return saida.Split('\0', StringSplitOptions.RemoveEmptyEntries)
                        .Where(r => !r.Split('/').Any(PastasIgnoradas.Contains) || r.EndsWith(".env", StringComparison.Ordinal))
                        .Take(opcoes.MaxArquivos)
                        .ToList();
                }
            }
            catch (System.ComponentModel.Win32Exception)
            {
                // git não instalado: cai na leitura da pasta.
            }
        }

        var lista = new List<string>();
        var pilha = new Stack<string>([raiz]);
        while (pilha.Count > 0 && lista.Count < opcoes.MaxArquivos)
        {
            var dir = pilha.Pop();
            try
            {
                foreach (var sub in Directory.EnumerateDirectories(dir))
                {
                    var info = new DirectoryInfo(sub);
                    if (!PastasIgnoradas.Contains(info.Name) && !info.Attributes.HasFlag(FileAttributes.ReparsePoint))
                        pilha.Push(sub);
                }
                foreach (var f in Directory.EnumerateFiles(dir))
                    lista.Add(Path.GetRelativePath(raiz, f).Replace('\\', '/'));
            }
            catch (UnauthorizedAccessException) { }
        }
        return lista;
    }

    static bool EhArquivoSensivel(string nome) =>
        nome is "id_rsa" or "id_ed25519" or "id_ecdsa" or ".npmrc" or ".pgpass" or "credentials.json"
        || nome.EndsWith(".pem", StringComparison.OrdinalIgnoreCase)
        || nome.EndsWith(".pfx", StringComparison.OrdinalIgnoreCase)
        || nome.EndsWith(".p12", StringComparison.OrdinalIgnoreCase)
        || nome.EndsWith(".key", StringComparison.OrdinalIgnoreCase)
        || (nome.StartsWith(".env", StringComparison.OrdinalIgnoreCase)
            && !ModeloDeEnv().IsMatch(nome));

    /// <summary>.env.example, .env.sample, .env.template e os nomes em português (.env.exemplo, .env.modelo).</summary>
    [GeneratedRegex(@"(?i)(example|exemplo|sample|amostra|template|modelo|dist)")]
    private static partial Regex ModeloDeEnv();

    // ---------- Segredos ----------

    static readonly (Regex Padrao, string Nome)[] SegredosConhecidos =
    [
        (ChavePrivada(), "chave privada"),
        (new Regex(@"\bAKIA[0-9A-Z]{16}\b", RegexOptions.Compiled), "chave da AWS"),
        (new Regex(@"\bgh[pousr]_[A-Za-z0-9]{36,}\b", RegexOptions.Compiled), "token do GitHub"),
        (new Regex(@"\bglpat-[A-Za-z0-9\-_]{20,}\b", RegexOptions.Compiled), "token do GitLab"),
        (new Regex(@"\bsk-ant-[A-Za-z0-9\-_]{20,}\b", RegexOptions.Compiled), "chave da Anthropic"),
        (new Regex(@"\bsk-(proj-)?[A-Za-z0-9]{32,}\b", RegexOptions.Compiled), "chave da OpenAI"),
        (new Regex(@"\bxox[baprs]-[A-Za-z0-9-]{10,}\b", RegexOptions.Compiled), "token do Slack"),
        (new Regex(@"\bAIza[0-9A-Za-z\-_]{35}\b", RegexOptions.Compiled), "chave do Google"),
        (new Regex(@"\bAPP_USR-[0-9a-f\-]{20,}\b", RegexOptions.Compiled), "credencial do Mercado Pago"),
        (new Regex(@"\$aact_[A-Za-z0-9_\-]{20,}", RegexOptions.Compiled), "chave do Asaas"),
        (new Regex(@"\b[0-9]{8,10}:AA[0-9A-Za-z_\-]{33}\b", RegexOptions.Compiled), "token de bot do Telegram"),
        (new Regex(@"\b(postgres(ql)?|mysql|mongodb(\+srv)?|redis|amqp)://[^:\s/'""]+:(?<senha>[^@\s'""]{3,})@", RegexOptions.Compiled | RegexOptions.IgnoreCase), "senha em URL de conexão"),
    ];

    [GeneratedRegex(@"-----BEGIN ([A-Z]+ )?PRIVATE KEY-----")]
    private static partial Regex ChavePrivada();

    [GeneratedRegex(@"(?i)\b(api[_-]?key|secret|client[_-]?secret|token|access[_-]?token|senha|password|passwd|pwd|jwt[_-]?(signing[_-]?)?key|signing[_-]?key)\b[""']?\s*[:=]\s*[""']([^""'\s]{8,})[""']")]
    private static partial Regex AtribuicaoSecreta();

    [GeneratedRegex(@"(?i)\b(password|pwd)\s*=\s*([^;""'\s]{4,})\s*;")]
    private static partial Regex SenhaEmConnectionString();

    [GeneratedRegex(@"(?i)^(x{3,}|\*+|changeme|change[-_]?me|placeholder|example|exemplo|your[-_].*|seu[-_].*|sua[-_].*|test(e)?|dummy|fake|senha|password|secret|null|undefined|true|false|<.*>|\$\{.*\}|\{\{.*\}\}|%.*%|process\.env.*|env\(.*\)|.*_dev_only|dev|local)$")]
    private static partial Regex ValorDeMentira();

    static void VerSegredo(string arquivo, int linha, string texto, bool ehTeste, List<AchadoBruto> saida)
    {
        foreach (var (padrao, nomeSegredo) in SegredosConhecidos)
        {
            var m = padrao.Match(texto);
            if (!m.Success)
                continue;
            var valor = m.Groups["senha"].Success ? m.Groups["senha"].Value : m.Value;
            if (ValorDeMentira().IsMatch(valor))
                continue;
            saida.Add(Novo(RegraSeguranca.Segredo, ehTeste ? Severidade.Alta : Severidade.Critica, arquivo, linha,
                Mascarar(texto, valor), $"Possível {nomeSegredo} no código. Troque a credencial e leve para variável de ambiente ou cofre.", true,
                chaveExtra: valor));
            return;
        }

        foreach (var m in new[] { AtribuicaoSecreta().Match(texto), SenhaEmConnectionString().Match(texto) })
        {
            if (!m.Success)
                continue;
            var valor = m.Groups[m.Groups.Count - 1].Value;
            if (ValorDeMentira().IsMatch(valor))
                continue;
            saida.Add(Novo(RegraSeguranca.Segredo, ehTeste ? Severidade.Media : Severidade.Alta, arquivo, linha,
                Mascarar(texto, valor), "Valor secreto escrito direto no código. Leve para variável de ambiente ou cofre.", true,
                chaveExtra: valor));
            return;
        }
    }

    static string Mascarar(string linha, string segredo)
    {
        // Sem valor para trocar, não arrisca: não mostra a linha.
        if (string.IsNullOrEmpty(segredo))
            return "(linha omitida: contém credencial)";
        var visivel = segredo.Length > 8 ? segredo[..4] : "";
        var mascarado = linha.Replace(segredo, visivel + new string('•', 8), StringComparison.Ordinal).Trim();
        return mascarado.Length > 240 ? mascarado[..240] + "…" : mascarado;
    }

    // ---------- Dado pessoal em log (LGPD) ----------

    [GeneratedRegex(@"(console\.(log|info|warn|error|debug)|\blog(ger)?\.(info|warn|warning|error|debug|trace|fatal|log|Log\w*)|_logger\.\w+|\bLog\.(Information|Warning|Error|Debug|Fatal|Verbose)|\bprint\s*\(|Console\.Write(Line)?|logging\.\w+)\s*\(", RegexOptions.IgnoreCase)]
    private static partial Regex ChamadaDeLog();

    [GeneratedRegex(@"(?i)\b(cpf|rg|e-?mail|telefone|celular|whats(app)?|phone|senha|password|cart(ao|ão)|card(Number)?|cvv|data_?nascimento|nascimento|endere(c|ç)o)\b")]
    private static partial Regex DadoPessoal();

    [GeneratedRegex("\"(?:[^\"\\\\]|\\\\.)*\"|'(?:[^'\\\\]|\\\\.)*'|`(?:[^`\\\\]|\\\\.)*`")]
    private static partial Regex Literal();

    [GeneratedRegex(@"\{[^{}]*\}")]
    private static partial Regex Buraco();

    /// <summary>
    /// Tira o texto fixo das strings e deixa só o que vira valor: variáveis, argumentos e os buracos de
    /// interpolação/placeholder ({email}, ${cpf}). "Senha trocada" no texto não vaza nada; {senha} ou usuario.Cpf vaza.
    /// </summary>
    static string SoValores(string linha) =>
        Literal().Replace(linha, m => " " + string.Join(" ", Buraco().Matches(m.Value).Select(b => b.Value)) + " ");

    static void VerDadoPessoalEmLog(string arquivo, int linha, string texto, List<AchadoBruto> saida)
    {
        if (!ChamadaDeLog().IsMatch(texto))
            return;
        var valor = DadoPessoal().Match(SoValores(texto));
        if (valor.Success)
        {
            var sev = valor.Value.ToLowerInvariant() is "senha" or "password" or "cvv" ? Severidade.Critica : Severidade.Alta;
            saida.Add(Novo(RegraSeguranca.DadoPessoalEmLog, sev, arquivo, linha, Recortar(texto),
                $"Log grava dado pessoal ({valor.Value}). LGPD: mascare ou tire do log.", true));
            return;
        }
        var citado = DadoPessoal().Match(texto);
        if (citado.Success)
            saida.Add(Novo(RegraSeguranca.DadoPessoalEmLog, Severidade.Media, arquivo, linha, Recortar(texto),
                $"Mensagem de log cita {citado.Value}: confira se algum argumento leva o dado da pessoa.", true));
    }

    // ---------- SQLite (proibido no ecossistema: só Postgres) ----------

    [GeneratedRegex(@"(?i)(""(better-)?sqlite3?""\s*:|Microsoft\.EntityFrameworkCore\.Sqlite|Microsoft\.Data\.Sqlite|System\.Data\.SQLite|\bUseSqlite\s*\(|provider\s*=\s*""sqlite""|^\s*import\s+sqlite3|from\s+['""](better-)?sqlite3?['""]|require\(['""](better-)?sqlite3?['""]\)|Data Source=[^;""]+\.(db|sqlite3?)\b)")]
    private static partial Regex UsoDeSqlite();

    static void VerSqlite(string arquivo, string nome, int linha, string texto, List<AchadoBruto> saida)
    {
        if (nome.Equals("package-lock.json", StringComparison.OrdinalIgnoreCase))
            return;
        if (!UsoDeSqlite().IsMatch(texto))
            return;
        saida.Add(Novo(RegraSeguranca.SqliteProibido, Severidade.Alta, arquivo, linha, Recortar(texto),
            "SQLite é proibido pela política desta empresa, até em demonstração. Use o Postgres.", true));
    }

    static string Recortar(string s)
    {
        s = s.Trim();
        return s.Length > 240 ? s[..240] + "…" : s;
    }

    public static AchadoBruto Novo(RegraSeguranca regra, Severidade sev, string arquivo, int? linha, string trecho,
        string descricao, bool temCorrecao, string? chaveExtra = null)
    {
        // A impressão digital não usa a linha: o mesmo achado continua coberto pela exceção se o código mudar de lugar.
        var baseDigital = $"{regra}|{arquivo}|{(chaveExtra is null ? NormalizarTrecho(trecho) : Hash(chaveExtra))}";
        return new AchadoBruto(regra, sev, arquivo, linha, trecho, descricao, temCorrecao, Hash(baseDigital));
    }

    static string NormalizarTrecho(string t) => Regex.Replace(t, @"\s+", " ").Trim();

    static string Hash(string s) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(s)));
}
