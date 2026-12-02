using System.Text.Json;

namespace ProibidoEntrada.Esteira;

public enum Plataforma { Local, GitHub, GitLab, Azure }

/// <summary>De onde a pipeline está rodando e, se for PR/MR, origem, destino e commit da origem.</summary>
public sealed record ContextoCi(Plataforma Plataforma, bool EhPedido, string? Origem, string? Destino, string? ShaOrigem)
{
    public static ContextoCi Detectar(Func<string, string?> env)
    {
        string? V(string n) => env(n) is { Length: > 0 } v ? v : null;

        if (V("GITHUB_ACTIONS") == "true")
        {
            var pr = V("GITHUB_EVENT_NAME") is "pull_request" or "pull_request_target";
            // GITHUB_SHA num PR é o merge de teste (já contém o destino); a ponta da origem está no evento.
            string? sha = null;
            if (pr && V("GITHUB_EVENT_PATH") is { } caminho && File.Exists(caminho))
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(caminho));
                if (doc.RootElement.TryGetProperty("pull_request", out var p))
                    sha = p.GetProperty("head").GetProperty("sha").GetString();
            }
            return new(Plataforma.GitHub, pr, V("GITHUB_HEAD_REF"), V("GITHUB_BASE_REF"), sha);
        }
        if (V("GITLAB_CI") == "true")
            return new(Plataforma.GitLab, V("CI_PIPELINE_SOURCE") == "merge_request_event",
                V("CI_MERGE_REQUEST_SOURCE_BRANCH_NAME"), V("CI_MERGE_REQUEST_TARGET_BRANCH_NAME"),
                V("CI_MERGE_REQUEST_SOURCE_BRANCH_SHA") ?? V("CI_COMMIT_SHA"));
        if (string.Equals(V("TF_BUILD"), "true", StringComparison.OrdinalIgnoreCase))
            return new(Plataforma.Azure, V("BUILD_REASON") == "PullRequest",
                SemRefsHeads(V("SYSTEM_PULLREQUEST_SOURCEBRANCH")), SemRefsHeads(V("SYSTEM_PULLREQUEST_TARGETBRANCH")),
                V("SYSTEM_PULLREQUEST_SOURCECOMMITID"));
        return new(Plataforma.Local, false, null, null, null);
    }

    static string? SemRefsHeads(string? r) => r?.StartsWith("refs/heads/", StringComparison.Ordinal) == true ? r["refs/heads/".Length..] : r;
}
