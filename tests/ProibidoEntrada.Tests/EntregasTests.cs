using Microsoft.EntityFrameworkCore;
using ProibidoEntrada.Application;
using ProibidoEntrada.Domain;
using ProibidoEntrada.Infrastructure.Persistencia;
using Shouldly;
using Xunit;

namespace ProibidoEntrada.Tests;

/// <summary>Tempo de cada tarefa em dev/hml/prod, voltas e DORA, a partir das linhas que a esteira grava.</summary>
public sealed class EntregasTests
{
    static readonly OpcoesEntregas O = new();
    static readonly DateTimeOffset Agora = new(2026, 12, 6, 12, 0, 0, TimeSpan.Zero);
    int seq;

    string Linha(string ambiente, string quando, string? origem = null, string? chegaram = null, int? pr = null,
        string? prAberto = null, string? primeiroCommit = null, int falhas = 0, bool semTarefa = false)
    {
        var t = semTarefa ? null : CalculoEntregas.LerBranch(origem, O.Tipos);
        var campos = new List<string>
        {
            $"\"hash\":\"h{++seq:D3}\"", $"\"ambiente\":\"{ambiente}\"", $"\"commit\":\"c{seq}\"", $"\"quando\":\"{quando}\"",
            $"\"excecao\":false", $"\"esteira_falhas\":{falhas}",
        };
        if (origem is not null) campos.Add($"\"origem\":\"{origem}\"");
        if (pr is not null) campos.Add($"\"pr\":{pr}");
        if (prAberto is not null) campos.Add($"\"pr_aberto_em\":\"{prAberto}\"");
        if (primeiroCommit is not null) campos.Add($"\"primeiro_commit_em\":\"{primeiroCommit}\"");
        if (t is { } x) campos.Add($"\"tarefa\":\"{x.Tarefa}\",\"dev\":\"{x.Dev}\",\"tipo\":\"{x.Tipo}\"");
        if (chegaram is not null)
            campos.Add("\"chegaram\":[" + string.Join(',', chegaram.Split(',').Select(c => $"{{\"tarefa\":\"{c}\"}}")) + "]");
        return "{" + string.Join(',', campos) + "}";
    }

    List<string> Historico() =>
    [
        // Tarefa 100 (ana): 4h codando, 2h de revisão, 20h esperando em dev, 30h em homologação.
        Linha("dev", "2026-12-01T14:00:00+00:00", "fix/ana/100", "100", 1, "2026-12-01T12:00:00Z", "2026-12-01T08:00:00Z"),
        // Tarefa 200 (bia): a esteira barrou uma vez antes de entrar.
        Linha("dev", "2026-12-01T18:00:00+00:00", "feat/bia/200", "200", 2, "2026-12-01T15:00:00Z", "2026-12-01T09:00:00Z", falhas: 1),
        Linha("hml", "2026-12-02T10:00:00+00:00", "dev", "100", 3),
        Linha("main", "2026-12-03T16:00:00+00:00", "hml", "100", 4),
        // Reabriu: outro PR da 100 em dev depois de já ter entrado.
        Linha("dev", "2026-12-04T10:00:00+00:00", "fix/ana/100", "100", 5, "2026-12-04T09:00:00Z", "2026-12-04T08:00:00Z"),
        // Hotfix da 100 direto em produção, depois de ela já estar lá.
        Linha("main", "2026-12-05T11:00:00+00:00", "hotfix/ana/100", "100", 6, "2026-12-05T10:00:00Z", "2026-12-05T09:00:00Z"),
    ];

    List<EventoEntrega> Eventos(IEnumerable<string> linhas) =>
        linhas.Select(l => CalculoEntregas.LerLinha("org/app", l, O, Agora)).OfType<EventoEntrega>().ToList();

    [Fact]
    public void Le_linha_nova_linha_antiga_e_ignora_lixo()
    {
        var nova = CalculoEntregas.LerLinha("org/app", Linha("dev", "2026-12-01T14:00:00+00:00", "fix/ana/100", "100", 1), O, Agora)!;
        (nova.Tarefa, nova.Dev, nova.Tipo, nova.Chegaram).ShouldBe(("100", "ana", "fix", "100"));

        // Linha gravada antes desta versão: sem campo tarefa nem chegaram. A tarefa vem do nome da branch.
        var antiga = CalculoEntregas.LerLinha("org/app", Linha("dev", "2026-11-20T10:00:00+00:00", "feat/caio/77", pr: 9, semTarefa: true), O, Agora)!;
        (antiga.Tarefa, antiga.Dev, antiga.Chegaram).ShouldBe(("77", "caio", "77"));

        var promocaoAntiga = CalculoEntregas.LerLinha("org/app", Linha("hml", "2026-11-21T10:00:00+00:00", "dev", pr: 10), O, Agora)!;
        promocaoAntiga.Tarefa.ShouldBeNull();
        promocaoAntiga.Chegaram.ShouldBe("");

        CalculoEntregas.LerLinha("org/app", "{não é json", O, Agora).ShouldBeNull();
        CalculoEntregas.LerLinha("org/app", "{\"ambiente\":\"dev\"}", O, Agora).ShouldBeNull();
    }

    [Fact]
    public void Mede_cada_etapa_da_tarefa_e_conta_as_voltas()
    {
        var r = CalculoEntregas.Calcular(Eventos(Historico()), [new FalhaQa("200", Agora)], O, Agora, 30);

        var t100 = r.Tarefas.Single(t => t.Tarefa == "100");
        (t100.HorasDesenvolvimento, t100.HorasRevisao, t100.HorasAteHml, t100.HorasHomologacao, t100.HorasTotal)
            .ShouldBe((4.0, 2.0, 20.0, 30.0, 56.0));
        t100.Situacao.ShouldBe("Em produção");
        t100.Voltas.ShouldBe(new Voltas(Reabriu: 1, EsteiraBarrou: 0, Hotfix: 1, QaReprovou: 0, Total: 2));
        t100.PrecisaAjuda.ShouldBeTrue();

        var t200 = r.Tarefas.Single(t => t.Tarefa == "200");
        t200.Situacao.ShouldBe("Em dev");
        t200.Voltas.ShouldBe(new Voltas(0, 1, 0, 1, 2));
        t200.PrecisaAjuda.ShouldBeTrue();

        r.Devs.Single(d => d.Dev == "ana").MedianaHorasAteProd.ShouldBe(56.0);
        r.Etapas.Single(e => e.Nome == "Homologação").MedianaHoras.ShouldBe(30.0);
    }

    [Fact]
    public void Empresa_que_nao_conta_reprovacao_do_qa_nao_avisa_por_ela()
    {
        var o = new OpcoesEntregas { Contar = [Volta.Reabriu, Volta.EsteiraBarrou, Volta.Hotfix] };
        var r = CalculoEntregas.Calcular(Eventos(Historico()), [new FalhaQa("200", Agora)], o, Agora, 30);
        var t200 = r.Tarefas.Single(t => t.Tarefa == "200");
        t200.Voltas.Total.ShouldBe(1);
        t200.PrecisaAjuda.ShouldBeFalse();
    }

    [Fact]
    public void Dora_no_periodo()
    {
        var d = CalculoEntregas.Calcular(Eventos(Historico()), [], O, Agora, 28).Dora;
        d.DeploysProducao.ShouldBe(2);              // promoção para main + hotfix
        d.DeploysPorSemana.ShouldBe(0.5);           // 2 em 4 semanas
        d.Hotfixes.ShouldBe(1);
        d.TaxaFalha.ShouldBe(50.0);
        d.LeadTimeHoras.ShouldBe(56.0);             // tarefa 100: primeiro commit até produção
        d.RestauracaoHoras.ShouldBe(2.0);           // hotfix: primeiro commit 09:00, produção 11:00
        d.FaixaLeadTime.ShouldBe("Alta");           // entre 1 dia e 1 semana
    }

    [Fact]
    public void Tarefa_fora_do_periodo_nao_entra()
    {
        var r = CalculoEntregas.Calcular(Eventos(Historico()), [], O, Agora.AddDays(60), 30);
        r.Tarefas.ShouldBeEmpty();
        r.Dora.DeploysProducao.ShouldBe(0);
        r.Dora.FaixaLeadTime.ShouldBe("Sem dado");
    }

    sealed class AvisosAnotados : IAvisos
    {
        public List<(string Tarefa, Voltas Voltas)> Feitos { get; } = [];
        public Task TarefaPrecisaDeAjuda(string repositorio, string tarefa, string? dev, Voltas voltas, CancellationToken ct)
        {
            Feitos.Add((tarefa, voltas));
            return Task.CompletedTask;
        }
    }

    [Fact]
    public async Task Importa_cada_linha_uma_vez_e_reprovacao_do_qa_que_atinge_o_limite_avisa()
    {
        var quem = new Quem("11222333000181", Papel.Qa);
        var relogio = new Relogio();
        var db = new AppDb(new DbContextOptionsBuilder<AppDb>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options, quem, relogio);
        var avisos = new AvisosAnotados();
        var entregas = new ServicoEntregas(db, O, relogio, avisos);

        var linhas = Historico();
        (await entregas.Importar([("org/app", linhas)], default)).ShouldBe(6);
        await db.SaveChangesAsync();
        (await entregas.Importar([("org/app", linhas)], default)).ShouldBe(0);   // a próxima descoberta traz as mesmas linhas

        var h = new Historia { ProjetoId = Guid.NewGuid(), Codigo = "200", Titulo = "Tarefa da bia" };
        var c = new CasoTeste { HistoriaId = h.Id, Titulo = "Fluxo principal" };
        db.AddRange(h, c);
        await db.SaveChangesAsync();
        var qa = new CicloQa(db, quem, relogio, entregas);

        await qa.RegistrarExecucao(c.Id, TipoExecucao.Normal, ResultadoExecucao.Passou, null, null, default);
        avisos.Feitos.ShouldBeEmpty();
        // 1 da esteira + 1 do QA = 2: atinge o limite e avisa.
        await qa.RegistrarExecucao(c.Id, TipoExecucao.Normal, ResultadoExecucao.Falhou, null, null, default);
        avisos.Feitos.ShouldHaveSingleItem().ShouldBe(("200", new Voltas(0, 1, 0, 1, 2)));
    }
}
