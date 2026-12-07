using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;
using ProibidoEntrada.Contratos;

namespace ProibidoEntrada.Agente.Coletores;

/// <summary>Certificado TLS de cada endereço configurado em PE_TLS (host ou host:porta).</summary>
public sealed class ColetorCertificados(OpcoesAgente o)
{
    public async Task<List<InfoCertificado>> Coletar(CancellationToken ct)
    {
        var saida = new List<InfoCertificado>();
        foreach (var alvo in o.AlvosTls.Take(100))
            saida.Add(await Ler(alvo, ct));
        return saida;
    }

    static async Task<InfoCertificado> Ler(string alvo, CancellationToken ct)
    {
        var partes = alvo.Split(':');
        var host = partes[0];
        var porta = partes.Length > 1 && int.TryParse(partes[1], out var p) ? p : 443;
        try
        {
            using var tempo = CancellationTokenSource.CreateLinkedTokenSource(ct);
            tempo.CancelAfter(TimeSpan.FromSeconds(10));
            using var tcp = new TcpClient();
            await tcp.ConnectAsync(host, porta, tempo.Token);
            SslPolicyErrors erros = SslPolicyErrors.None;
            // Aceita para conseguir ler o certificado mesmo inválido; o erro vira o risco CERT-CADEIA-INVALIDA.
            await using var ssl = new SslStream(tcp.GetStream(), false, (_, _, _, e) => { erros = e; return true; });
            await ssl.AuthenticateAsClientAsync(new SslClientAuthenticationOptions { TargetHost = host }, tempo.Token);
            var cert = ssl.RemoteCertificate is { } rc ? new X509Certificate2(rc) : null;
            return new InfoCertificado
            {
                Alvo = $"{host}:{porta}",
                Conectou = true,
                ValidoAte = cert?.NotAfter.ToUniversalTime(),
                Emissor = cert?.GetNameInfo(X509NameType.SimpleName, true),
#pragma warning disable SYSLIB0039 // ler o protocolo antigo é justamente o que queremos detectar
                Protocolo = ssl.SslProtocol.ToString(),
#pragma warning restore SYSLIB0039
                CadeiaValida = erros == SslPolicyErrors.None,
            };
        }
        catch (Exception ex) when (ex is SocketException or IOException or OperationCanceledException or System.Security.Authentication.AuthenticationException)
        {
            return new InfoCertificado { Alvo = $"{host}:{porta}", Conectou = false, Erro = ex.GetType().Name + ": " + ex.Message };
        }
    }
}

/// <summary>
/// Contas no GitHub, no GitLab e no Azure DevOps, com o token do próprio cliente. O token fica só no agente:
/// o painel nunca recebe nem guarda credencial de repositório.
/// </summary>
public sealed class ColetorGit(OpcoesAgente o, IHttpClientFactory fabrica)
{
    const int MaxRepos = 200;

    public async Task<List<InfoContaGit>> Coletar(CancellationToken ct)
    {
        var saida = new List<InfoContaGit>();
        if (o.GithubToken is { } gh)
            saida.Add(await Proteger("GitHub", () => Github(gh, ct)));
        if (o.GitlabToken is { } gl)
            saida.Add(await Proteger("GitLab", () => Gitlab(gl, ct)));
        if (o.AzureToken is { } az)
            saida.Add(o.AzureUrl is { } url
                ? await Proteger("Azure DevOps", () => Azure(az, url, ct))
                : new InfoContaGit { Provedor = "Azure DevOps", Conectou = false, Erro = "Defina PE_AZURE_URL (https://dev.azure.com/sua-org)." });
        return saida;
    }

    static async Task<InfoContaGit> Proteger(string provedor, Func<Task<InfoContaGit>> f)
    {
        try { return await f(); }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
        {
            return new InfoContaGit { Provedor = provedor, Conectou = false, Erro = ex.Message };
        }
    }

    // ---------- GitHub ----------

    async Task<InfoContaGit> Github(string token, CancellationToken ct)
    {
        var http = fabrica.CreateClient("github");
        http.BaseAddress = new Uri("https://api.github.com/");
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        http.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        http.DefaultRequestHeaders.Add("X-GitHub-Api-Version", "2022-11-28");

        var eu = await http.GetFromJsonAsync<JsonElement>("user", ct);
        var repos = new List<InfoRepoRemoto>();
        for (var pagina = 1; pagina <= 5 && repos.Count < MaxRepos; pagina++)
        {
            var lista = await http.GetFromJsonAsync<JsonElement>($"user/repos?per_page=100&page={pagina}&affiliation=owner,organization_member", ct);
            if (lista.GetArrayLength() == 0)
                break;
            foreach (var r in lista.EnumerateArray())
            {
                if (repos.Count >= MaxRepos)
                    break;
                var nome = r.GetProperty("full_name").GetString()!;
                var branch = r.TryGetProperty("default_branch", out var b) ? b.GetString() : null;
                var arquivado = r.GetProperty("archived").GetBoolean();
                var (protegida, revisao, force) = arquivado || branch is null ? (null, null, null) : await ProtecaoGithub(http, nome, branch, ct);
                var auditoria = arquivado ? [] : await AuditoriaGithub(http, nome, ct);
                var governanca = arquivado ? [] : await GovernancaGithub(http, nome, ct);
                repos.Add(new InfoRepoRemoto
                {
                    Nome = nome,
                    Publico = !r.GetProperty("private").GetBoolean(),
                    Arquivado = arquivado,
                    BranchPadrao = branch,
                    BranchProtegida = protegida,
                    ExigeRevisao = revisao,
                    PermiteForcePush = force,
                    UltimoPush = r.TryGetProperty("pushed_at", out var pu) && pu.ValueKind == JsonValueKind.String ? pu.GetDateTimeOffset() : null,
                    Auditoria = auditoria,
                    Governanca = governanca,
                });
            }
        }
        return new InfoContaGit { Provedor = "GitHub", Conta = eu.GetProperty("login").GetString() ?? "", Conectou = true, Repos = repos };
    }

    const int MaxLinhasAuditoria = 5000;

    /// <summary>
    /// Registro da esteira na branch auditoria (os dois últimos anos). Repositório sem a esteira dá 404: lista vazia.
    /// </summary>
    static async Task<List<string>> AuditoriaGithub(HttpClient http, string repo, CancellationToken ct)
    {
        using var lista = await http.GetAsync($"repos/{repo}/contents/auditoria?ref=auditoria", ct);
        if (!lista.IsSuccessStatusCode)
            return [];
        var arquivos = (await lista.Content.ReadFromJsonAsync<JsonElement>(ct)).EnumerateArray()
            .Select(a => a.GetProperty("path").GetString()!)
            .Where(p => p.EndsWith(".jsonl", StringComparison.Ordinal))
            .Order(StringComparer.Ordinal).TakeLast(2);
        var linhas = new List<string>();
        foreach (var caminho in arquivos)
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, $"repos/{repo}/contents/{caminho}?ref=auditoria");
            req.Headers.Accept.Clear();
            req.Headers.Accept.ParseAdd("application/vnd.github.raw+json");
            using var r = await http.SendAsync(req, ct);
            if (r.IsSuccessStatusCode)
                linhas.AddRange((await r.Content.ReadAsStringAsync(ct)).Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
        }
        return linhas.Count > MaxLinhasAuditoria ? linhas[^MaxLinhasAuditoria..] : linhas;
    }

    /// <summary>Pastas onde moram as instruções, skills e regras das ferramentas de IA.</summary>
    static readonly string[] PastasDeIa = [".claude", ".claude/skills", ".claude/agents", ".claude/commands", ".github", ".github/instructions", ".github/prompts", ".cursor", ".cursor/rules"];
    static readonly string[] ArquivosDeIa = ["CLAUDE.md", "AGENTS.md", ".mcp.json", ".cursorrules", ".claude/CLAUDE.md", ".claude/settings.json", ".github/copilot-instructions.md"];

    /// <summary>
    /// O que orienta a IA neste repositório: arquivos de instrução, skills, subagentes, comandos e regras.
    /// Lê só a listagem das pastas (o conteúdo não sai do GitHub). No máximo uma chamada por pasta que existe.
    /// </summary>
    static async Task<List<string>> GovernancaGithub(HttpClient http, string repo, CancellationToken ct)
    {
        var achados = new List<string>();
        async Task<List<(string Nome, string Tipo)>> Listar(string pasta)
        {
            using var r = await http.GetAsync($"repos/{repo}/contents/{pasta}", ct);
            if (!r.IsSuccessStatusCode)
                return [];
            var j = await r.Content.ReadFromJsonAsync<JsonElement>(ct);
            return j.ValueKind != JsonValueKind.Array ? []
                : j.EnumerateArray().Select(e => (e.GetProperty("path").GetString()!, e.GetProperty("type").GetString()!)).ToList();
        }

        var existentes = new HashSet<string>(StringComparer.Ordinal);
        foreach (var (n, _) in await Listar(""))
            existentes.Add(n);
        foreach (var pasta in PastasDeIa)
        {
            var pai = pasta.Contains('/') ? pasta[..pasta.LastIndexOf('/')] : "";
            if (!existentes.Contains(pasta) || (pai != "" && !existentes.Contains(pai)))
                continue;
            foreach (var (n, tipo) in await Listar(pasta))
            {
                existentes.Add(n);
                // Dentro de skills/agents/commands/instructions/prompts/rules cada item é uma peça de governança.
                if (pasta.Count(c => c == '/') == 1)
                    achados.Add(n);
            }
        }
        achados.AddRange(ArquivosDeIa.Where(existentes.Contains));
        return achados.Distinct().Order(StringComparer.Ordinal).Take(200).ToList();
    }

    /// <summary>
    /// Proteção clássica (só admin lê os detalhes) e rulesets (quem lê o repositório lê as regras).
    /// O que não der para saber fica null e vira aviso, não risco.
    /// </summary>
    static async Task<(bool?, bool?, bool?)> ProtecaoGithub(HttpClient http, string repo, string branch, CancellationToken ct)
    {
        var b = Uri.EscapeDataString(branch);
        bool? protegida = null, revisao = null, force = null;

        using (var r = await http.GetAsync($"repos/{repo}/branches/{b}", ct))
            if (r.IsSuccessStatusCode)
                protegida = (await r.Content.ReadFromJsonAsync<JsonElement>(ct)).GetProperty("protected").GetBoolean();

        using (var r = await http.GetAsync($"repos/{repo}/rules/branches/{b}", ct))
        {
            if (r.IsSuccessStatusCode)
            {
                var tipos = (await r.Content.ReadFromJsonAsync<JsonElement>(ct)).EnumerateArray()
                    .Select(x => x.GetProperty("type").GetString()).ToHashSet();
                if (tipos.Count > 0)
                {
                    protegida = true;
                    if (tipos.Contains("pull_request")) revisao = true;
                    if (tipos.Contains("non_fast_forward")) force = false;
                }
            }
        }

        if (protegida == true)
        {
            using var r = await http.GetAsync($"repos/{repo}/branches/{b}/protection", ct);
            if (r.IsSuccessStatusCode)
            {
                var p = await r.Content.ReadFromJsonAsync<JsonElement>(ct);
                revisao ??= p.TryGetProperty("required_pull_request_reviews", out var rv)
                            && rv.TryGetProperty("required_approving_review_count", out var n) && n.GetInt32() > 0;
                if (force is null && p.TryGetProperty("allow_force_pushes", out var af))
                    force = af.GetProperty("enabled").GetBoolean();
            }
        }
        return (protegida, revisao, force);
    }

    // ---------- GitLab ----------

    async Task<InfoContaGit> Gitlab(string token, CancellationToken ct)
    {
        var http = fabrica.CreateClient("gitlab");
        http.BaseAddress = new Uri(o.GitlabUrl, "api/v4/");
        http.DefaultRequestHeaders.Add("PRIVATE-TOKEN", token);

        var eu = await http.GetFromJsonAsync<JsonElement>("user", ct);
        var repos = new List<InfoRepoRemoto>();
        for (var pagina = 1; pagina <= 5 && repos.Count < MaxRepos; pagina++)
        {
            var lista = await http.GetFromJsonAsync<JsonElement>($"projects?membership=true&per_page=100&page={pagina}&archived=false", ct);
            if (lista.GetArrayLength() == 0)
                break;
            foreach (var r in lista.EnumerateArray())
            {
                if (repos.Count >= MaxRepos)
                    break;
                var id = r.GetProperty("id").GetInt64();
                var branch = r.TryGetProperty("default_branch", out var b) && b.ValueKind == JsonValueKind.String ? b.GetString() : null;
                bool? protegida = null, force = null, revisao = null;
                if (branch is not null)
                {
                    using var pr = await http.GetAsync($"projects/{id}/protected_branches/{Uri.EscapeDataString(branch)}", ct);
                    if (pr.StatusCode == System.Net.HttpStatusCode.NotFound)
                        protegida = false;
                    else if (pr.IsSuccessStatusCode)
                    {
                        protegida = true;
                        var p = await pr.Content.ReadFromJsonAsync<JsonElement>(ct);
                        force = p.TryGetProperty("allow_force_push", out var f) && f.GetBoolean();
                    }
                    using var ap = await http.GetAsync($"projects/{id}/approvals", ct);
                    if (ap.IsSuccessStatusCode)
                    {
                        var a = await ap.Content.ReadFromJsonAsync<JsonElement>(ct);
                        revisao = a.TryGetProperty("approvals_before_merge", out var n) && n.GetInt32() > 0;
                    }
                }
                repos.Add(new InfoRepoRemoto
                {
                    Nome = r.GetProperty("path_with_namespace").GetString()!,
                    Publico = r.TryGetProperty("visibility", out var v) && v.GetString() == "public",
                    Arquivado = r.TryGetProperty("archived", out var ar) && ar.GetBoolean(),
                    BranchPadrao = branch,
                    BranchProtegida = protegida,
                    ExigeRevisao = revisao,
                    PermiteForcePush = force,
                    UltimoPush = r.TryGetProperty("last_activity_at", out var la) && la.ValueKind == JsonValueKind.String ? la.GetDateTimeOffset() : null,
                });
            }
        }
        return new InfoContaGit { Provedor = "GitLab", Conta = eu.GetProperty("username").GetString() ?? "", Conectou = true, Repos = repos };
    }

    // ---------- Azure DevOps ----------

    const string ApiAzure = "api-version=7.1";
    const string PoliticaMinimoRevisores = "fa4e907d-c16b-4a4c-9dfa-4906e5d171dd";
    const string PoliticaRevisoresObrigatorios = "fd2167ab-b0be-447a-8ec8-39368250530e";

    async Task<InfoContaGit> Azure(string token, Uri url, CancellationToken ct)
    {
        var http = fabrica.CreateClient("azure");
        http.BaseAddress = url;
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Basic",
            Convert.ToBase64String(System.Text.Encoding.ASCII.GetBytes(":" + token)));
        http.DefaultRequestHeaders.Accept.ParseAdd("application/json");

        var lista = await JsonAzure(http, $"_apis/git/repositories?{ApiAzure}", ct)
                    ?? throw new HttpRequestException("O token não tem acesso aos repositórios (precisa de Code: Read).");
        var politicasPorProjeto = new Dictionary<string, List<JsonElement>?>();
        var repos = new List<InfoRepoRemoto>();
        foreach (var r in lista.GetProperty("value").EnumerateArray().Take(MaxRepos))
        {
            var projeto = r.GetProperty("project");
            var idProjeto = projeto.GetProperty("id").GetString()!;
            var desativado = r.TryGetProperty("isDisabled", out var d) && d.GetBoolean();
            var refBranch = r.TryGetProperty("defaultBranch", out var b) && b.ValueKind == JsonValueKind.String ? b.GetString() : null;
            bool? protegida = null, revisao = null;
            if (!desativado && refBranch is not null)
            {
                if (!politicasPorProjeto.TryGetValue(idProjeto, out var politicas))
                    politicasPorProjeto[idProjeto] = politicas = await PoliticasAzure(http, idProjeto, ct);
                if (politicas is not null)
                    (protegida, revisao) = ProtecaoAzure(politicas, r.GetProperty("id").GetString()!, refBranch);
            }
            repos.Add(new InfoRepoRemoto
            {
                Nome = $"{projeto.GetProperty("name").GetString()}/{r.GetProperty("name").GetString()}",
                Publico = projeto.TryGetProperty("visibility", out var v) && v.GetString() == "public",
                Arquivado = desativado,
                BranchPadrao = refBranch?.Replace("refs/heads/", ""),
                BranchProtegida = protegida,
                ExigeRevisao = revisao,
                // Force push no Azure é permissão de segurança, não política de branch; fica sem dizer.
                PermiteForcePush = null,
            });
        }
        return new InfoContaGit { Provedor = "Azure DevOps", Conta = url.AbsolutePath.Trim('/'), Conectou = true, Repos = repos };
    }

    /// <summary>Todas as políticas do projeto (paginadas). null quando o token não pode ler.</summary>
    static async Task<List<JsonElement>?> PoliticasAzure(HttpClient http, string projeto, CancellationToken ct)
    {
        var saida = new List<JsonElement>();
        string? continuacao = null;
        for (var pagina = 0; pagina < 20; pagina++)
        {
            var caminho = $"{Uri.EscapeDataString(projeto)}/_apis/policy/configurations?{ApiAzure}&$top=200"
                          + (continuacao is null ? "" : "&continuationToken=" + Uri.EscapeDataString(continuacao));
            using var resp = await http.GetAsync(caminho, ct);
            if (!EhJson(resp))
                return null;
            var corpo = await resp.Content.ReadFromJsonAsync<JsonElement>(ct);
            saida.AddRange(corpo.GetProperty("value").EnumerateArray().Select(x => x.Clone()));
            continuacao = resp.Headers.TryGetValues("x-ms-continuationtoken", out var c) ? c.FirstOrDefault() : null;
            if (string.IsNullOrEmpty(continuacao))
                break;
        }
        return saida;
    }

    /// <summary>
    /// No Azure Repos qualquer política obrigatória na branch já impede push direto (só entra por PR).
    /// Revisão conta quando exige aprovação de alguém que não é o autor, ou revisor obrigatório.
    /// </summary>
    public static (bool Protegida, bool ExigeRevisao) ProtecaoAzure(IEnumerable<JsonElement> politicas, string idRepo, string refBranch)
    {
        var aplicaveis = politicas.Where(p =>
            p.TryGetProperty("isEnabled", out var e) && e.GetBoolean()
            && p.TryGetProperty("isBlocking", out var bl) && bl.GetBoolean()
            && !(p.TryGetProperty("isDeleted", out var del) && del.GetBoolean())
            && p.TryGetProperty("settings", out var s) && s.TryGetProperty("scope", out var escopos)
            && escopos.EnumerateArray().Any(x => ValeParaBranch(x, idRepo, refBranch))).ToList();

        var revisao = aplicaveis.Any(p =>
        {
            var tipo = p.GetProperty("type").GetProperty("id").GetString();
            var s = p.GetProperty("settings");
            if (tipo == PoliticaRevisoresObrigatorios)
                return true;
            return tipo == PoliticaMinimoRevisores
                   && s.TryGetProperty("minimumApproverCount", out var n) && n.GetInt32() > 0
                   && !(s.TryGetProperty("creatorVoteCounts", out var autor) && autor.GetBoolean());
        });
        return (aplicaveis.Count > 0, revisao);
    }

    static bool ValeParaBranch(JsonElement escopo, string idRepo, string refBranch)
    {
        if (escopo.TryGetProperty("repositoryId", out var r) && r.ValueKind == JsonValueKind.String
            && !string.Equals(r.GetString(), idRepo, StringComparison.OrdinalIgnoreCase))
            return false;
        if (!escopo.TryGetProperty("refName", out var rf) || rf.ValueKind != JsonValueKind.String)
            return true;
        var nome = rf.GetString()!;
        var prefixo = escopo.TryGetProperty("matchKind", out var m) && string.Equals(m.GetString(), "Prefix", StringComparison.OrdinalIgnoreCase);
        return prefixo ? refBranch.StartsWith(nome, StringComparison.OrdinalIgnoreCase) : string.Equals(refBranch, nome, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Token inválido no Azure volta 203 com a página de login em HTML, não 401.</summary>
    static bool EhJson(HttpResponseMessage r) =>
        r.StatusCode == System.Net.HttpStatusCode.OK && r.Content.Headers.ContentType?.MediaType == "application/json";

    static async Task<JsonElement?> JsonAzure(HttpClient http, string caminho, CancellationToken ct)
    {
        using var resp = await http.GetAsync(caminho, ct);
        if (resp.StatusCode is System.Net.HttpStatusCode.Unauthorized or System.Net.HttpStatusCode.NonAuthoritativeInformation)
            throw new HttpRequestException("Token do Azure DevOps recusado (vencido ou sem acesso à organização).");
        return EhJson(resp) ? await resp.Content.ReadFromJsonAsync<JsonElement>(ct) : null;
    }
}
