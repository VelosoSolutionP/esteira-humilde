namespace ProibidoEntrada.Agente;

/// <summary>Tudo por variável de ambiente (PE_*), para caber num docker compose sem arquivo extra.</summary>
public sealed class OpcoesAgente
{
    /// <summary>Endereço do painel. Exige https, a não ser que PE_INSEGURO_HTTP=1 (só para rede interna ou teste).</summary>
    public Uri Painel { get; init; } = null!;
    /// <summary>Convite de uso único gerado no painel. Depois da primeira entrada não é mais usado.</summary>
    public string? Matricula { get; init; }
    public string Nome { get; init; } = "";
    /// <summary>Onde a credencial do agente fica guardada (volume próprio, arquivo 0600).</summary>
    public string PastaDados { get; init; } = "/dados";
    /// <summary>Onde o /etc e o /proc do servidor estão montados (somente leitura).</summary>
    public string RaizHost { get; init; } = "/host";
    /// <summary>Proxy do Docker que só libera leitura. Vazio = não olha containers.</summary>
    public Uri? Docker { get; init; }
    /// <summary>Pasta com os repositórios do cliente (somente leitura). Vazio = não lê código.</summary>
    public string? Repos { get; init; }
    public List<string> AlvosTls { get; init; } = [];
    public bool ConsultarDependencias { get; init; } = true;
    public bool ProibirSqlite { get; init; }
    public string? GithubToken { get; init; }
    public string? GitlabToken { get; init; }
    public Uri GitlabUrl { get; init; } = new("https://gitlab.com/");
    /// <summary>PAT do Azure DevOps com Code: Read.</summary>
    public string? AzureToken { get; init; }
    /// <summary>Organização (https://dev.azure.com/minha-org) ou coleção do Azure DevOps Server.</summary>
    public Uri? AzureUrl { get; init; }

    public static OpcoesAgente DoAmbiente(Func<string, string?> env)
    {
        string? V(string n) => env(n) is { Length: > 0 } v ? v.Trim() : null;
        var painel = V("PE_PAINEL") ?? throw new InvalidOperationException("Defina PE_PAINEL (endereço do painel).");
        if (!Uri.TryCreate(painel.TrimEnd('/') + "/", UriKind.Absolute, out var uri))
            throw new InvalidOperationException("PE_PAINEL não é um endereço válido.");
        if (uri.Scheme != Uri.UriSchemeHttps && V("PE_INSEGURO_HTTP") != "1")
            throw new InvalidOperationException("PE_PAINEL precisa ser https. Para rede interna de teste, PE_INSEGURO_HTTP=1.");

        return new OpcoesAgente
        {
            Painel = uri,
            Matricula = V("PE_MATRICULA"),
            Nome = V("PE_NOME") ?? "",
            PastaDados = V("PE_DADOS") ?? "/dados",
            RaizHost = V("PE_HOST_RAIZ") ?? "/host",
            Docker = V("PE_DOCKER") is { } d ? new Uri(d.TrimEnd('/') + "/") : null,
            Repos = V("PE_REPOS"),
            AlvosTls = (V("PE_TLS") ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList(),
            ConsultarDependencias = V("PE_OSV") != "0",
            ProibirSqlite = V("PE_PROIBIR_SQLITE") == "1",
            GithubToken = V("PE_GITHUB_TOKEN"),
            GitlabToken = V("PE_GITLAB_TOKEN"),
            GitlabUrl = V("PE_GITLAB_URL") is { } g ? new Uri(g.TrimEnd('/') + "/") : new Uri("https://gitlab.com/"),
            AzureToken = V("PE_AZURE_TOKEN"),
            AzureUrl = V("PE_AZURE_URL") is { } az ? new Uri(az.TrimEnd('/') + "/") : null,
        };
    }

    public static string Versao => typeof(OpcoesAgente).Assembly.GetName().Version?.ToString(3) ?? "0.0.0";
}
