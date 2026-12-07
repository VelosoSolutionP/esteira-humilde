using Microsoft.EntityFrameworkCore;
using ProibidoEntrada.Application;
using ProibidoEntrada.Domain;
using ProibidoEntrada.Infrastructure.Persistencia;
using Shouldly;
using Xunit;

namespace ProibidoEntrada.Tests;

/// <summary>Custo e tempo de IA por tarefa, nota do jeito de pedir, governança e recomendações.</summary>
public sealed class IaTests
{
    static readonly OpcoesIa O = new();

    [Fact]
    public void Custo_pelo_prefixo_mais_longo_e_cache_com_o_peso_certo()
    {
        // Opus 5.5: 4/20 por milhão; escrita 5 min = 1,25 × 4 = 5; escrita 1 h = 8; leitura 0,20.
        var t = new TokensModelo("claude-opus-5-5", 1_000_000, 1_000_000, 1_000_000, 1_000_000, 1_000_000);
        CalculoIa.Custo(t, O).ShouldBe(4m + 20m + 5m + 8m + 0.20m);
        // "claude-sonnet-5-5[1m]" casa com sonnet-5-5, não com sonnet-5.
        CalculoIa.Preco("claude-sonnet-5-5[1m]", O)!.CacheLeitura.ShouldBe(0.10m);
        CalculoIa.Preco("claude-sonnet-5", O)!.CacheLeitura.ShouldBe(0.20m);
        CalculoIa.Custo(t with { Modelo = "modelo-desconhecido" }, O).ShouldBe(0m);
    }

    [Fact]
    public void Nota_do_jeito_de_pedir()
    {
        CalculoIa.NotaPrompt(10, 0, 0, 0, 0).ShouldBe(100);
        CalculoIa.NotaPrompt(10, 10, 10, 5, 5).ShouldBe(0);
        CalculoIa.NotaPrompt(10, 2, 4, 1, 0).ShouldBe(78);   // 100 − 6 − 10 − 6
        CalculoIa.NotaPrompt(0, 0, 0, 0, 0).ShouldBe(0);
    }

    [Theory]
    [InlineData("git@github.com:org/app.git", "org/app")]
    [InlineData("https://github.com/org/app", "org/app")]
    [InlineData("https://x:token@gitlab.com/grupo/sub/app.git", "grupo/sub/app")]
    [InlineData("https://dev.azure.com/org/proj/_git/app", "org/proj/app")]
    [InlineData("ssh://git@ssh.dev.azure.com/v3/org/proj/app", "org/proj/app")]
    [InlineData("org/app", "org/app")]
    [InlineData(null, null)]
    public void Repositorio_sem_endereco_nem_credencial(string? remoto, string? esperado) =>
        CalculoIa.NormalizarRepo(remoto).ShouldBe(esperado);

    [Fact]
    public void Governanca_conta_instrucoes_skills_subagentes_e_ganchos()
    {
        var g = CalculoIa.Governanca("org/app", ["CLAUDE.md", ".claude/skills/migration", ".claude/skills/tela", ".claude/agents/revisor.md", ".claude/settings.json"], 3);
        (g.Instrucoes, g.Skills, g.Subagentes, g.Hooks, g.Nota).ShouldBe((true, 2, 1, true, 5));
        CalculoIa.Governanca("org/vazio", [], 1).Nota.ShouldBe(0);
    }

    static SessaoRecebida Sessao(string id, string branch, int prompts = 10, int curtos = 0, int semCtx = 0, int correcoes = 0,
        long saida = 100_000, string modelo = "claude-opus-5-5", bool plano = false) =>
        new("claude-code", id, "git@github.com:org/app.git", branch,
            new DateTimeOffset(2026, 12, 5, 9, 0, 0, TimeSpan.Zero), new DateTimeOffset(2026, 12, 5, 11, 0, 0, TimeSpan.Zero), 90,
            [new TokensModelo(modelo, 1_000, saida, 0, 50_000, 100_000)], null,
            prompts, curtos, semCtx, correcoes, 0, 20, 0, 0, plano, 0);

    [Fact]
    public async Task Recebe_sessao_regrava_quando_retomada_e_recomenda()
    {
        var relogio = new Relogio();
        var dono = new Quem("11222333000181", Papel.Dono);
        var db = new AppDb(new DbContextOptionsBuilder<AppDb>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options, dono, relogio);
        var oe = new OpcoesEntregas();
        var ia = new ServicoIa(db, dono, O, oe, relogio, new ServicoEntregas(db, oe, relogio));

        var chave = await ia.CriarChave("ana", default);
        chave.Chave.ShouldStartWith($"{chave.Id}.pe_ia_");
        var segredo = chave.Chave[(chave.Chave.IndexOf('.') + 1)..];
        (await ia.Autenticar(chave.Id, segredo, default)).ShouldNotBeNull();
        (await ia.Autenticar(chave.Id, segredo + "x", default)).ShouldBeNull();

        var s = await ia.Receber(chave.Id, Sessao("s1", "fix/ana/100", prompts: 5, curtos: 3, semCtx: 4, correcoes: 2), default);
        (s.Dev, s.Repositorio, s.Tarefa).ShouldBe(("ana", "org/app", "100"));
        // 1k entrada × 4 + 100k saída × 20 + 50k escrita 1 h × 8 + 100k leitura × 0,20 = 0,004 + 2 + 0,4 + 0,02
        s.CustoUsd.ShouldBe(2.424m);

        // Sessão retomada manda tudo de novo: atualiza a mesma linha.
        await ia.Receber(chave.Id, Sessao("s1", "fix/ana/100", prompts: 6, curtos: 3, semCtx: 4, correcoes: 2), default);
        for (var i = 2; i <= 4; i++)
            await ia.Receber(chave.Id, Sessao($"s{i}", "fix/ana/100", prompts: 6, curtos: 3, semCtx: 4, correcoes: 2), default);
        (await db.SessoesIa.CountAsync()).ShouldBe(4);

        await Should.ThrowAsync<RegraVioladaException>(() => ia.Receber(chave.Id, Sessao("x", "dev") with { Ferramenta = "gpt-qualquer" }, default));

        var r = await ia.Resumo(30, default);
        r.Totais.Sessoes.ShouldBe(4);
        r.Totais.Horas.ShouldBe(6.0);
        r.Tarefas.ShouldHaveSingleItem().Sessoes.ShouldBe(4);
        r.Devs.Single().NotaPrompt!.Value.ShouldBeLessThan(60);
        // Pedidos ruins viram recomendação de treino; 4 sessões sem plano nem subagente viram orquestração.
        r.Recomendacoes.ShouldContain(x => x.Tipo == "Prompt" && x.Prioridade == "Alta");
        r.Recomendacoes.ShouldContain(x => x.Tipo == "Orquestração" && x.Porque.Contains("100"));
        r.Recomendacoes.ShouldContain(x => x.Tipo == "Plano");               // plano não configurado
        r.Recomendacoes.ShouldNotContain(x => x.Tipo == "Governança");       // o agente não leu o repositório: não afirma que falta

        // Dev não cuida de chave.
        var dev = new ServicoIa(db, new Quem("11222333000181", Papel.Dev), O, oe, relogio);
        await Should.ThrowAsync<SemPermissaoException>(() => dev.CriarChave("bia", default));

        await ia.Revogar(chave.Id, default);
        (await ia.Autenticar(chave.Id, segredo, default)).ShouldBeNull();
    }

    [Fact]
    public void Plano_por_api_mais_caro_que_assinatura_vira_recomendacao()
    {
        var o = new OpcoesIa { Cobranca = "api", PlanoMensalUsdPorDev = 100m };
        var devs = new List<DevIa> { new("ana", 10, 3, 20, 150m, 450m, 80, 0.2, 2, 1, 3, 85, 0) };
        var sessoes = new List<SessaoIa> { new() { Dev = "ana", CustoUsd = 150m, TokensCacheLeitura = 90, TokensEntrada = 10 } };
        var r = CalculoIa.Recomendar(sessoes, [], devs, [], ["ana", "caio"], o, 2);
        r.ShouldContain(x => x.Tipo == "Plano" && x.Titulo.Contains("Assinatura"));
        r.ShouldContain(x => x.Tipo == "Adoção" && x.Porque.Contains("caio"));
        r.ShouldNotContain(x => x.Tipo == "Custo");   // cache em 90%
    }
}
