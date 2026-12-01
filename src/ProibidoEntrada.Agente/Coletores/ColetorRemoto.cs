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
/// Contas no GitHub e no GitLab, com o token do próprio cliente. O token fica só no agente:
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
                });
            }
        }
        return new InfoContaGit { Provedor = "GitHub", Conta = eu.GetProperty("login").GetString() ?? "", Conectou = true, Repos = repos };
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
}
