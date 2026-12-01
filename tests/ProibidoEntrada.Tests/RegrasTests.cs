using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using ProibidoEntrada.Application;
using ProibidoEntrada.Domain;
using ProibidoEntrada.Infrastructure.Persistencia;
using ProibidoEntrada.Varredura;
using Shouldly;
using Xunit;

namespace ProibidoEntrada.Tests;

sealed class Relogio : TimeProvider
{
    DateTimeOffset agora = new(2026, 11, 13, 12, 0, 0, TimeSpan.Zero);
    public override DateTimeOffset GetUtcNow() => agora = agora.AddSeconds(1);
}

sealed class Quem(string cnpj, Papel papel) : IUsuarioAtual
{
    public string? Cnpj { get; set; } = cnpj;
    public Guid? Id { get; set; } = Guid.NewGuid();
    public Papel? Papel { get; set; } = papel;
}

sealed class Cenario
{
    public const string Cnpj = "11222333000181";
    public Quem Usuario { get; } = new(Cnpj, Papel.Qa);
    public Relogio Relogio { get; } = new();
    public AppDb Db { get; }
    public CicloQa Qa { get; }
    public Guid CasoId { get; }
    public Guid HistoriaId { get; }

    public Cenario(string? nomeBanco = null)
    {
        var o = new DbContextOptionsBuilder<AppDb>().UseInMemoryDatabase(nomeBanco ?? Guid.NewGuid().ToString()).Options;
        Db = new AppDb(o, Usuario, Relogio);
        Qa = new CicloQa(Db, Usuario, Relogio);
        var p = new Projeto { Nome = "TNR", CaminhoRepositorio = "/repos/x" };
        var h = new Historia { ProjetoId = p.Id, Codigo = "US-001", Titulo = "Pedido no cardápio" };
        var c = new CasoTeste { HistoriaId = h.Id, Titulo = "Fecha pedido com Pix" };
        Db.AddRange(p, h, c);
        Db.SaveChanges();
        CasoId = c.Id;
        HistoriaId = h.Id;
    }

    public Task<ResultadoExecucaoDto> Rodar(TipoExecucao t, ResultadoExecucao r) =>
        Qa.RegistrarExecucao(CasoId, t, r, "obs", null, CancellationToken.None);

    public async Task<Defeito> DefeitoAbertoECorrigido()
    {
        await Rodar(TipoExecucao.Normal, ResultadoExecucao.Falhou);
        for (var i = 0; i < 3; i++)
            await Rodar(TipoExecucao.Triagem, ResultadoExecucao.Falhou);
        var d = await Db.Defeitos.SingleAsync();
        await Qa.Publicar(d.Id, default);
        Usuario.Papel = Papel.Dev;
        await Qa.MarcarCorrigido(d.Id, default);
        Usuario.Papel = Papel.Qa;
        return d;
    }
}

public class CicloQaTests
{
    [Fact]
    public async Task Reprovado_nao_e_defeito_sem_triagem()
    {
        var c = new Cenario();
        var r = await c.Rodar(TipoExecucao.Normal, ResultadoExecucao.Falhou);
        r.StatusCaso.ShouldBe(StatusCaso.Reprovado);
        (await c.Db.Defeitos.CountAsync()).ShouldBe(0);
    }

    [Fact]
    public async Task Tres_falhas_em_tres_viram_rascunho_e_quarta_triagem_e_recusada()
    {
        var c = new Cenario();
        await c.Rodar(TipoExecucao.Normal, ResultadoExecucao.Falhou);
        await c.Rodar(TipoExecucao.Triagem, ResultadoExecucao.Falhou);
        await c.Rodar(TipoExecucao.Triagem, ResultadoExecucao.Falhou);
        var r = await c.Rodar(TipoExecucao.Triagem, ResultadoExecucao.Falhou);

        r.DefeitoCriadoId.ShouldNotBeNull();
        (await c.Db.Defeitos.SingleAsync()).Status.ShouldBe(StatusDefeito.Rascunho);
        await Should.ThrowAsync<RegraVioladaException>(() => c.Rodar(TipoExecucao.Triagem, ResultadoExecucao.Falhou));
    }

    [Fact]
    public async Task Triagem_com_um_passou_e_falha_do_teste_sem_defeito()
    {
        var c = new Cenario();
        await c.Rodar(TipoExecucao.Normal, ResultadoExecucao.Falhou);
        await c.Rodar(TipoExecucao.Triagem, ResultadoExecucao.Falhou);
        await c.Rodar(TipoExecucao.Triagem, ResultadoExecucao.Passou);
        var r = await c.Rodar(TipoExecucao.Triagem, ResultadoExecucao.Falhou);

        r.StatusCaso.ShouldBe(StatusCaso.FalhaDoTeste);
        (await c.Db.Defeitos.CountAsync()).ShouldBe(0);
    }

    [Fact]
    public async Task Triagem_sem_falha_normal_e_recusada()
    {
        var c = new Cenario();
        await Should.ThrowAsync<RegraVioladaException>(() => c.Rodar(TipoExecucao.Triagem, ResultadoExecucao.Falhou));
    }

    [Fact]
    public async Task So_qa_ou_dono_publica_rascunho()
    {
        var c = new Cenario();
        var d = await c.Qa.RascunhoDaExploracao(c.HistoriaId, "Botão some no celular", null, Severidade.Media, default);
        c.Usuario.Papel = Papel.Dev;
        await Should.ThrowAsync<SemPermissaoException>(() => c.Qa.Publicar(d.Id, default));
        c.Usuario.Papel = Papel.Qa;
        (await c.Qa.Publicar(d.Id, default)).Status.ShouldBe(StatusDefeito.Aberto);
    }

    [Fact]
    public async Task Defeito_so_fecha_com_reteste_tres_de_tres()
    {
        var c = new Cenario();
        var d = await c.DefeitoAbertoECorrigido();

        await c.Rodar(TipoExecucao.Reteste, ResultadoExecucao.Passou);
        await c.Rodar(TipoExecucao.Reteste, ResultadoExecucao.Passou);
        await Should.ThrowAsync<RegraVioladaException>(() => c.Qa.Fechar(d.Id, default));

        await c.Rodar(TipoExecucao.Reteste, ResultadoExecucao.Passou);
        (await c.Qa.Fechar(d.Id, default)).Status.ShouldBe(StatusDefeito.Fechado);
        (await c.Db.Casos.SingleAsync()).Status.ShouldBe(StatusCaso.Aprovado);
    }

    [Fact]
    public async Task Reteste_que_falha_reabre_o_defeito()
    {
        var c = new Cenario();
        var d = await c.DefeitoAbertoECorrigido();
        await c.Rodar(TipoExecucao.Reteste, ResultadoExecucao.Passou);
        await c.Rodar(TipoExecucao.Reteste, ResultadoExecucao.Falhou);
        (await c.Db.Defeitos.SingleAsync(x => x.Id == d.Id)).Status.ShouldBe(StatusDefeito.Aberto);
    }

    [Fact]
    public async Task Exploratorio_sem_caso_nao_fecha()
    {
        var c = new Cenario();
        var d = await c.Qa.RascunhoDaExploracao(c.HistoriaId, "Texto cortado", null, Severidade.Baixa, default);
        await c.Qa.Publicar(d.Id, default);
        c.Usuario.Papel = Papel.Dev;
        await c.Qa.MarcarCorrigido(d.Id, default);
        c.Usuario.Papel = Papel.Qa;
        var ex = await Should.ThrowAsync<RegraVioladaException>(() => c.Qa.Fechar(d.Id, default));
        ex.Message.ShouldContain("Vincule");
    }

    [Fact]
    public async Task Regressao_so_recebe_caso_aprovado()
    {
        var c = new Cenario();
        await Should.ThrowAsync<RegraVioladaException>(() => c.Qa.PromoverRegressao(c.CasoId, default));
        await c.Rodar(TipoExecucao.Normal, ResultadoExecucao.Passou);
        (await c.Qa.PromoverRegressao(c.CasoId, default)).NaRegressao.ShouldBeTrue();
    }
}

public class PortaoTests
{
    static readonly DateOnly Hoje = new(2026, 11, 13);

    static List<Achado> Achados() =>
    [
        new() { Severidade = Severidade.Critica, ImpressaoDigital = "a" },
        new() { Severidade = Severidade.Alta, ImpressaoDigital = "b" },
        new() { Severidade = Severidade.Media, ImpressaoDigital = "c" },
    ];

    [Fact]
    public void Observacao_nao_barra_mas_conta_o_que_barraria()
    {
        var r = Portao.Avaliar(ModoPortao.Observacao, Achados(), [], Hoje);
        r.Resultado.ShouldBe(ResultadoPortao.SoObservou);
        r.BarrariaSeAtivo.ShouldBe(2);
    }

    [Fact]
    public void Barrar_trava_critico_e_alto()
    {
        Portao.Avaliar(ModoPortao.Barrar, Achados(), [], Hoje).Resultado.ShouldBe(ResultadoPortao.Barrou);
    }

    [Fact]
    public void Excecao_valida_cobre_e_vencida_nao()
    {
        var excecoes = new[]
        {
            new Excecao { ImpressaoDigital = "a", ValidaAte = Hoje.AddDays(10) },
            new Excecao { ImpressaoDigital = "b", ValidaAte = Hoje.AddDays(-1) },
        };
        var r = Portao.Avaliar(ModoPortao.Barrar, Achados(), excecoes, Hoje);
        r.Resultado.ShouldBe(ResultadoPortao.Barrou);
        r.CobertosPorExcecao.ShouldBe(1);

        var tudoCoberto = new[]
        {
            new Excecao { ImpressaoDigital = "a", ValidaAte = Hoje },
            new Excecao { ImpressaoDigital = "b", ValidaAte = Hoje },
        };
        Portao.Avaliar(ModoPortao.Barrar, Achados(), tudoCoberto, Hoje).Resultado.ShouldBe(ResultadoPortao.Passou);
    }
}

public class ScannerTests : IDisposable
{
    readonly string raiz = Directory.CreateTempSubdirectory("pe-teste-").FullName;

    public void Dispose() => Directory.Delete(raiz, true);

    ScannerDeterministico Scanner() => new(
        new OpcoesVarredura { RaizPermitida = raiz, ConsultarDependencias = false },
        new ConsultaOsv(new HttpClient()),
        NullLogger<ScannerDeterministico>.Instance);

    void Arquivo(string rel, string conteudo)
    {
        var p = Path.Combine(raiz, "app", rel);
        Directory.CreateDirectory(Path.GetDirectoryName(p)!);
        File.WriteAllText(p, conteudo);
    }

    [Fact]
    public async Task Acha_segredo_log_com_cpf_sqlite_e_env_e_nao_grava_o_segredo()
    {
        const string chave = "AKIAABCDEFGHIJKLMNOP";
        Arquivo("src/config.ts", $"const aws = \"{chave}\";\nconst senha = \"changeme\";\n");
        Arquivo("src/pedido.ts", "console.log('cliente', cliente.cpf);\n");
        Arquivo("package.json", "{ \"dependencies\": { \"better-sqlite3\": \"11.0.0\" } }");
        Arquivo(".env", "X=1");
        Arquivo(".env.exemplo", "X=");
        Arquivo(".env.example", "X=");
        Arquivo("node_modules/lib/x.js", $"const k = \"{chave}\";");

        var r = await Scanner().VarrerAsync(Path.Combine(raiz, "app"), default);

        var porRegra = r.Achados.GroupBy(a => a.Regra).ToDictionary(g => g.Key, g => g.ToList());
        porRegra[RegraSeguranca.Segredo].Count.ShouldBe(1);
        porRegra[RegraSeguranca.Segredo][0].Trecho.ShouldNotContain(chave);
        porRegra[RegraSeguranca.DadoPessoalEmLog].Count.ShouldBe(1);
        porRegra[RegraSeguranca.SqliteProibido].Count.ShouldBe(1);
        porRegra[RegraSeguranca.ArquivoSensivel].Count.ShouldBe(1);
        r.Achados.ShouldNotContain(a => a.Arquivo.Contains("node_modules"));
    }

    [Fact]
    public async Task Senha_em_url_de_conexao_sai_mascarada()
    {
        // Regressão: o grupo da senha era o errado; o trecho saía sem máscara ou a varredura quebrava.
        Arquivo("db.ts", "const a = 'postgres://app:S3nhaForte99@db:5432/x';\nconst b = \"mongodb+srv://u:OutraSenha77@c.net/db\";\n");
        var r = await Scanner().VarrerAsync(Path.Combine(raiz, "app"), default);
        var s = r.Achados.Where(a => a.Regra == RegraSeguranca.Segredo).ToList();
        s.Count.ShouldBe(2);
        s.ShouldAllBe(a => !a.Trecho.Contains("S3nhaForte99") && !a.Trecho.Contains("OutraSenha77") && a.Trecho.Contains("••••"));
    }

    [Fact]
    public async Task Palavra_no_texto_do_log_e_media_e_variavel_e_alta()
    {
        Arquivo("a.cs", "Console.WriteLine($\"Senha de {address.Value} trocada\");\nlogger.LogInformation(\"Cliente {Email} entrou\", u.Email);\nconsole.log('pedido', cliente.cpf);");
        var r = await Scanner().VarrerAsync(Path.Combine(raiz, "app"), default);
        r.Achados.Single(a => a.Linha == 1).Severidade.ShouldBe(Severidade.Media);
        r.Achados.Single(a => a.Linha == 2).Severidade.ShouldBe(Severidade.Alta);
        r.Achados.Single(a => a.Linha == 3).Severidade.ShouldBe(Severidade.Alta);
    }

    [Fact]
    public async Task Impressao_digital_nao_muda_quando_a_linha_muda()
    {
        Arquivo("a.ts", "const t = \"ghp_123456789012345678901234567890123456\";");
        var antes = (await Scanner().VarrerAsync(Path.Combine(raiz, "app"), default)).Achados.Single();
        Arquivo("a.ts", "\n\n// comentário\nconst t = \"ghp_123456789012345678901234567890123456\";");
        var depois = (await Scanner().VarrerAsync(Path.Combine(raiz, "app"), default)).Achados.Single();
        depois.Linha.ShouldNotBe(antes.Linha);
        depois.ImpressaoDigital.ShouldBe(antes.ImpressaoDigital);
    }

    [Fact]
    public async Task Recusa_pasta_fora_da_raiz_permitida()
    {
        await Should.ThrowAsync<CaminhoInvalidoException>(() => Scanner().VarrerAsync("/etc", default));
        await Should.ThrowAsync<CaminhoInvalidoException>(() => Scanner().VarrerAsync(raiz + "/../", default));
    }
}

public class TenantEAuditoriaTests
{
    [Fact]
    public async Task Empresa_nao_ve_nem_grava_dado_de_outra()
    {
        var banco = Guid.NewGuid().ToString();
        var a = new Cenario(banco);
        var outra = new Quem("99888777000166", Papel.Dono);
        var o = new DbContextOptionsBuilder<AppDb>().UseInMemoryDatabase(banco).Options;
        await using var dbB = new AppDb(o, outra, new Relogio());

        (await dbB.Projetos.CountAsync()).ShouldBe(0);
        (await dbB.Casos.CountAsync()).ShouldBe(0);

        var projetoDeA = await a.Db.Projetos.SingleAsync();
        dbB.Attach(projetoDeA);
        projetoDeA.Nome = "invadido";
        await Should.ThrowAsync<SemPermissaoException>(() => dbB.SaveChangesAsync());
    }

    [Fact]
    public async Task Toda_gravacao_entra_na_auditoria_encadeada_e_sem_senha()
    {
        var c = new Cenario();
        c.Db.Usuarios.Add(new Usuario { Nome = "Ana", Email = "ana@x.com", SenhaHash = "HASH-SECRETO" });
        await c.Db.SaveChangesAsync();
        await c.Rodar(TipoExecucao.Normal, ResultadoExecucao.Passou);

        var linhas = await c.Db.Auditoria.OrderBy(x => x.Id).ToListAsync();
        linhas.Count.ShouldBeGreaterThanOrEqualTo(5);
        linhas.ShouldNotContain(l => l.Dados.Contains("HASH-SECRETO"));
        var anterior = "";
        foreach (var l in linhas)
        {
            l.HashAnterior.ShouldBe(anterior);
            AppDb.HashDoRegistro(l).ShouldBe(l.Hash);
            anterior = l.Hash;
        }
    }
}

public class VersaoCorrigidaTests
{
    [Fact]
    public void Escolhe_a_menor_correcao_acima_da_instalada()
    {
        ConsultaOsv.VersaoCorrigida("16.3.4", ["15.5.28", "16.4.1", "16.3.6"]).ShouldBe("16.3.6");
        ConsultaOsv.VersaoCorrigida("1.2.1", ["1.2.2"]).ShouldBe("1.2.2");
        ConsultaOsv.VersaoCorrigida("2.0.0", []).ShouldBeNull();
    }
}

public class ServicoVerificacaoTests
{
    sealed class ScannerFixo : IScannerSeguranca
    {
        public Task<ResultadoVarredura> VarrerAsync(string caminho, CancellationToken ct) => Task.FromResult(new ResultadoVarredura(10,
        [
            new(RegraSeguranca.Segredo, Severidade.Critica, "a.ts", 1, "x", "d", true, "f1"),
            new(RegraSeguranca.Dependencia, Severidade.Alta, "package-lock.json", null, "y", "d", true, "f2"),
            new(RegraSeguranca.DadoPessoalEmLog, Severidade.Media, "b.ts", 3, "z", "d", true, "f3"),
        ]));
    }

    sealed class TravaLivre : ITrava
    {
        public Task<IAsyncDisposable?> TentarAsync(string chave, TimeSpan validade) =>
            Task.FromResult<IAsyncDisposable?>(new Nada());

        sealed class Nada : IAsyncDisposable
        {
            public ValueTask DisposeAsync() => ValueTask.CompletedTask;
        }
    }

    [Fact]
    public async Task Conta_cada_achado_uma_vez_e_a_evidencia_confere_depois()
    {
        var banco = Guid.NewGuid().ToString();
        var c = new Cenario(banco);
        var projeto = await c.Db.Projetos.SingleAsync();
        var s = new ServicoVerificacao(c.Db, c.Usuario, new ScannerFixo(), new TravaLivre(), c.Relogio);

        var v = await s.Executar(projeto.Id, default);

        v.Status.ShouldBe(StatusVerificacao.Concluida);
        (v.Criticos, v.Altos, v.Medios).ShouldBe((1, 1, 1));
        v.Achados.Count.ShouldBe(3);
        v.BarrariaSeAtivo.ShouldBe(2);
        v.Portao.ShouldBe(ResultadoPortao.SoObservou);

        var o = new DbContextOptionsBuilder<AppDb>().UseInMemoryDatabase(banco).Options;
        await using var outroContexto = new AppDb(o, c.Usuario, c.Relogio);
        var s2 = new ServicoVerificacao(outroContexto, c.Usuario, new ScannerFixo(), new TravaLivre(), c.Relogio);
        (await s2.ConferirIntegridade(v.Id, default)).ShouldBeTrue();
    }
}
