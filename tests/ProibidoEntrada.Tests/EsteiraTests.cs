using System.Diagnostics;
using ProibidoEntrada.Esteira;
using Shouldly;
using Xunit;

namespace ProibidoEntrada.Tests;

/// <summary>Regra de promoção contra repositórios git de verdade (o mesmo que a pipeline vê).</summary>
public sealed class EsteiraTests : IDisposable
{
    readonly string pasta = Directory.CreateTempSubdirectory("pe-esteira-").FullName;

    public void Dispose()
    {
        try
        {
            // Os objetos do git ficam somente-leitura; no Windows é preciso limpá-los antes de apagar.
            foreach (var f in Directory.EnumerateFiles(pasta, "*", SearchOption.AllDirectories))
                File.SetAttributes(f, FileAttributes.Normal);
            Directory.Delete(pasta, true);
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    string Git(params string[] a)
    {
        var psi = new ProcessStartInfo("git") { WorkingDirectory = pasta, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var x in a) psi.ArgumentList.Add(x);
        psi.Environment["GIT_AUTHOR_NAME"] = psi.Environment["GIT_COMMITTER_NAME"] = "teste";
        psi.Environment["GIT_AUTHOR_EMAIL"] = psi.Environment["GIT_COMMITTER_EMAIL"] = "teste@exemplo";
        using var p = Process.Start(psi)!;
        var o = p.StandardOutput.ReadToEnd();
        var e = p.StandardError.ReadToEnd();
        p.WaitForExit();
        p.ExitCode.ShouldBe(0, $"git {string.Join(' ', a)}: {e}");
        return o.Trim();
    }

    void C(string msg) => Git("commit", "-q", "--allow-empty", "-m", msg);
    void Ir(string b) => Git("switch", "-q", b);
    void Nova(string b, string de) => Git("switch", "-q", "-c", b, de);
    void Mergear(string de, string em) { Ir(em); Git("merge", "-q", "--no-ff", de, "-m", $"merge {de} em {em}"); }

    Veredito Pr(string origem, string destino)
    {
        foreach (var b in new[] { "dev", "hml", "main" })
            Git("update-ref", $"refs/remotes/origin/{b}", b);
        var r = Promocao.Conferir(new PedidoPromocao { Origem = origem, Destino = destino, ShaOrigem = Git("rev-parse", origem) }, new HistoricoGit(pasta));
        return r.Veredito;
    }

    void Inicio()
    {
        Git("init", "-q", "-b", "main");
        C("base");
        Git("branch", "hml");
        Git("branch", "dev");
    }

    [Fact]
    public void Promocoes_repetidas_nao_acusam_os_proprios_merge_commits()
    {
        Inicio();
        Ir("dev"); C("feature A");
        Pr("dev", "hml").ShouldBe(Veredito.Promocao); Mergear("dev", "hml");
        Pr("hml", "main").ShouldBe(Veredito.Promocao); Mergear("hml", "main");
        Ir("dev"); C("feature B");
        Pr("dev", "hml").ShouldBe(Veredito.Promocao); Mergear("dev", "hml");
        Pr("hml", "main").ShouldBe(Veredito.Promocao);
    }

    [Fact]
    public void Feature_com_trabalho_nao_promovido_nao_pula_ambiente()
    {
        Inicio();
        Ir("dev"); C("feature A (não promovida)");
        Nova("feat/x", "dev"); C("X");
        Pr("feat/x", "main").ShouldBe(Veredito.PulandoAmbiente);
        Pr("feat/x", "hml").ShouldBe(Veredito.PulandoAmbiente);
        Pr("feat/x", "dev").ShouldBe(Veredito.Livre);
        Mergear("dev", "hml");
        Nova("feat/y", "hml"); C("Y");
        Pr("feat/y", "main").ShouldBe(Veredito.PulandoAmbiente);
    }

    [Fact]
    public void Hotfix_entra_e_quem_nao_trouxe_de_volta_e_barrado_ate_o_retorno()
    {
        Inicio();
        Ir("dev"); C("feature A");
        Mergear("dev", "hml");
        Nova("hotfix/h", "main"); C("hotfix");
        Pr("hotfix/h", "main").ShouldBe(Veredito.CriadaDoAmbiente);
        Mergear("hotfix/h", "main");

        Pr("hml", "main").ShouldBe(Veredito.HistoricoDivergente);
        Pr("main", "hml").ShouldBe(Veredito.Retorno);
        Ir("hml"); Git("merge", "-q", "main", "-m", "retorno");
        Pr("hml", "main").ShouldBe(Veredito.Promocao);

        Pr("dev", "hml").ShouldBe(Veredito.HistoricoDivergente);
        Pr("hml", "dev").ShouldBe(Veredito.Livre);
        Ir("dev"); Git("merge", "-q", "hml", "-m", "retorno");
        Pr("dev", "hml").ShouldBe(Veredito.Promocao);

        Nova("hotfix/h2", "hml"); C("hotfix hml");
        Pr("hotfix/h2", "hml").ShouldBe(Veredito.CriadaDoAmbiente);
    }

    [Fact]
    public void Erro_traz_commits_e_comando_para_corrigir()
    {
        Inicio();
        Ir("dev"); C("feature A (não promovida)");
        Nova("feat/x", "dev"); C("X");
        foreach (var b in new[] { "dev", "hml", "main" })
            Git("update-ref", $"refs/remotes/origin/{b}", b);
        var r = Promocao.Conferir(new PedidoPromocao { Origem = "feat/x", Destino = "main", ShaOrigem = Git("rev-parse", "feat/x") }, new HistoricoGit(pasta));
        r.Aprovado.ShouldBeFalse();
        r.Titulo.ShouldBe("Pulando ambiente");
        r.Commits!.ShouldHaveSingleItem().ShouldEndWith("feature A (não promovida)");
        r.Correcao.ShouldStartWith("git switch -c feat/x-main origin/main");
    }

    [Fact]
    public void Ambientes_configuraveis()
    {
        Inicio();
        Git("branch", "qa");
        Ir("dev"); C("feature");
        foreach (var b in new[] { "dev", "qa", "hml", "main" })
            Git("update-ref", $"refs/remotes/origin/{b}", b);
        var amb = new[] { "dev", "qa", "hml", "main" };
        Promocao.Conferir(new PedidoPromocao { Origem = "dev", Destino = "hml", ShaOrigem = Git("rev-parse", "dev"), Ambientes = amb }, new HistoricoGit(pasta))
            .Veredito.ShouldBe(Veredito.PulandoAmbiente);
        Promocao.Conferir(new PedidoPromocao { Origem = "dev", Destino = "qa", ShaOrigem = Git("rev-parse", "dev"), Ambientes = amb }, new HistoricoGit(pasta))
            .Veredito.ShouldBe(Veredito.Promocao);
    }

    [Fact]
    public void Detecta_github_gitlab_e_azure()
    {
        var ev = Path.Combine(pasta, "evento.json");
        File.WriteAllText(ev, """{"pull_request":{"head":{"sha":"abc123"}}}""");
        ContextoCi.Detectar(new Dictionary<string, string?>
        {
            ["GITHUB_ACTIONS"] = "true", ["GITHUB_EVENT_NAME"] = "pull_request", ["GITHUB_HEAD_REF"] = "fix/1",
            ["GITHUB_BASE_REF"] = "dev", ["GITHUB_EVENT_PATH"] = ev, ["GITHUB_SHA"] = "merge-de-teste",
        }.GetValueOrDefault).ShouldBe(new ContextoCi(Plataforma.GitHub, true, "fix/1", "dev", "abc123"));

        ContextoCi.Detectar(new Dictionary<string, string?>
        {
            ["GITLAB_CI"] = "true", ["CI_PIPELINE_SOURCE"] = "merge_request_event", ["CI_MERGE_REQUEST_SOURCE_BRANCH_NAME"] = "hml",
            ["CI_MERGE_REQUEST_TARGET_BRANCH_NAME"] = "main", ["CI_COMMIT_SHA"] = "def456",
        }.GetValueOrDefault).ShouldBe(new ContextoCi(Plataforma.GitLab, true, "hml", "main", "def456"));

        ContextoCi.Detectar(new Dictionary<string, string?>
        {
            ["TF_BUILD"] = "True", ["BUILD_REASON"] = "PullRequest", ["SYSTEM_PULLREQUEST_SOURCEBRANCH"] = "refs/heads/dev",
            ["SYSTEM_PULLREQUEST_TARGETBRANCH"] = "refs/heads/hml", ["SYSTEM_PULLREQUEST_SOURCECOMMITID"] = "789",
        }.GetValueOrDefault).ShouldBe(new ContextoCi(Plataforma.Azure, true, "dev", "hml", "789"));

        ContextoCi.Detectar(_ => null).Plataforma.ShouldBe(Plataforma.Local);
    }

    [Fact]
    public void Ini_no_costume_acbr()
    {
        var ini = Ini.Ler("""
            ; comentário
            [Esteira]
            Ambientes = dev,qa,hml,main
            remoto=upstream
            """);
        ini["esteira", "AMBIENTES"].ShouldBe("dev,qa,hml,main");
        ini["Esteira", "Remoto"].ShouldBe("upstream");
        ini["Esteira", "Nada"].ShouldBeNull();
    }
}
