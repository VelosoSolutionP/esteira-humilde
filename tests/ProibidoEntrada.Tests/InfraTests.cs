using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using ProibidoEntrada.Agente.Coletores;
using ProibidoEntrada.Application;
using ProibidoEntrada.Contratos;
using ProibidoEntrada.Domain;
using ProibidoEntrada.Infrastructure.Persistencia;
using ProibidoEntrada.Varredura;
using Shouldly;
using Xunit;

namespace ProibidoEntrada.Tests;

public class DiagnosticoTests
{
    static readonly DateTimeOffset Agora = new(2026, 11, 14, 12, 0, 0, TimeSpan.Zero);

    static string[] Codigos(Inventario i) => Diagnostico.Avaliar(i, Agora).Riscos.Select(r => r.Codigo).Order().ToArray();

    [Fact]
    public void Servidor_aberto_sem_firewall_e_ssh_com_senha()
    {
        var inv = new Inventario
        {
            Host = new InfoHost
            {
                Nome = "srv1",
                Portas = [new("tcp", "0.0.0.0", 22, false), new("tcp", "0.0.0.0", 6379, false), new("tcp", "127.0.0.1", 5432, true), new("tcp", "0.0.0.0", 8080, false)],
                Ssh = new InfoSsh { Lido = true, PermitRootLogin = "yes", MaxAuthTries = 3 },
                Firewall = new InfoFirewall { Ferramenta = "ufw", Ativo = false },
                Discos = [new("/", 100, 3)],
            },
        };
        var r = Diagnostico.Avaliar(inv, Agora);
        r.Riscos.Select(x => x.Codigo).Order().ShouldBe(
            ["HOST-BANCO-EXPOSTO", "HOST-DISCO-CHEIO", "HOST-PORTA-EXPOSTA", "HOST-SEM-FIREWALL", "HOST-SSH-ROOT", "HOST-SSH-SENHA"]);
        // Postgres em 127.0.0.1 não é exposto; Redis em 0.0.0.0 é crítico.
        r.Riscos.Single(x => x.Codigo == "HOST-BANCO-EXPOSTO").Detalhe.ShouldContain("6379");
        r.Riscos.Single(x => x.Codigo == "HOST-DISCO-CHEIO").Severidade.ShouldBe(Severidade.Critica);
        r.Riscos.Single(x => x.Codigo == "HOST-SSH-SENHA").Detalhe.ShouldContain("padrão do OpenSSH");
    }

    [Fact]
    public void Container_banco_publicado_sem_backup_e_porta_nao_conta_duas_vezes()
    {
        var inv = new Inventario
        {
            Host = new InfoHost { Nome = "srv1", Portas = [new("tcp", "0.0.0.0", 5432, false)], Firewall = new InfoFirewall { Ferramenta = "ufw", Ativo = true } },
            Containers =
            [
                new InfoContainer
                {
                    Nome = "banco", Imagem = "postgres:17", Estado = "running", Usuario = "postgres", PoliticaReinicio = "unless-stopped",
                    TemHealthcheck = true, LimiteMemoria = 1 << 30, Portas = [new("0.0.0.0", 5432, 5432, "tcp")],
                    VariaveisComCaraDeSegredo = ["POSTGRES_PASSWORD"],
                },
            ],
        };
        var r = Diagnostico.Avaliar(inv, Agora);
        r.Riscos.Select(x => x.Codigo).Order().ShouldBe(["BKP-NENHUM", "CONT-PORTA-PUBLICA", "CONT-SEGREDO-EM-VARIAVEL"]);
        r.Riscos.Single(x => x.Codigo == "CONT-PORTA-PUBLICA").Severidade.ShouldBe(Severidade.Critica);
    }

    [Fact]
    public void Backup_agendado_tira_a_suspeita()
    {
        var inv = new Inventario
        {
            Host = new InfoHost { Nome = "s", AgendamentosBackup = ["etc/cron.d/banco: pg_dump"], Firewall = new InfoFirewall { Ferramenta = "ufw", Ativo = true } },
            Containers = [new InfoContainer { Nome = "db", Imagem = "postgres:17", Estado = "running", Usuario = "postgres", PoliticaReinicio = "always", TemHealthcheck = true, LimiteMemoria = 1 }],
        };
        Codigos(inv).ShouldBeEmpty();
    }

    [Fact]
    public void Componente_do_agente_so_e_ignorado_com_imagem_certa_e_somente_leitura()
    {
        InfoContainer Proxy(string imagem, string modo) => new()
        {
            Nome = "pe-docker-proxy", Imagem = imagem, Estado = "running", Usuario = "", PoliticaReinicio = "unless-stopped",
            TemHealthcheck = true, LimiteMemoria = 1,
            MontagensSensiveis = [$"/var/run/docker.sock:/var/run/docker.sock:{modo}"],
            Rotulos = new() { [Contratos.Codigos.RotuloPapel] = "proxy-docker" },
        };
        var bom = Diagnostico.Avaliar(new Inventario { Containers = [Proxy("tecnativa/docker-socket-proxy:v0.4.1", "ro")] }, Agora);
        bom.Riscos.ShouldBeEmpty();
        bom.Avisos.ShouldContain(a => a.Contains("componente do proibido-ENTRADA"));

        // Alguém copiando o rótulo para se esconder: imagem diferente ou escrita no socket continua risco.
        Codigos(new Inventario { Containers = [Proxy("malicioso/qualquer:1", "ro")] }).ShouldContain("CONT-DOCKER-SOCK");
        Codigos(new Inventario { Containers = [Proxy("tecnativa/docker-socket-proxy:v0.4.1", "rw")] }).ShouldContain("CONT-DOCKER-SOCK");
    }

    [Fact]
    public void Certificado_vencendo_e_git_sem_protecao()
    {
        var inv = new Inventario
        {
            Certificados = [new InfoCertificado { Alvo = "site:443", Conectou = true, ValidoAte = Agora.AddDays(10), CadeiaValida = true, Protocolo = "Tls13" }],
            ContasGit =
            [
                new InfoContaGit
                {
                    Provedor = "GitHub", Conta = "x", Conectou = true,
                    Repos =
                    [
                        new InfoRepoRemoto { Nome = "x/api", BranchPadrao = "main", BranchProtegida = false },
                        new InfoRepoRemoto { Nome = "x/site", Publico = true, BranchPadrao = "main", BranchProtegida = true, ExigeRevisao = true, PermiteForcePush = false },
                        new InfoRepoRemoto { Nome = "x/velho", Publico = true, Arquivado = true },
                    ],
                },
            ],
        };
        var r = Diagnostico.Avaliar(inv, Agora);
        r.Riscos.Select(x => x.Codigo).Order().ShouldBe(["CERT-VENCENDO", "GIT-BRANCH-SEM-PROTECAO", "GIT-PUBLICO"]);
        r.Riscos.Single(x => x.Codigo == "CERT-VENCENDO").Severidade.ShouldBe(Severidade.Alta);
    }

    [Fact]
    public void Nota_pesa_cada_tipo_de_problema_e_um_pouco_mais_quando_espalhado()
    {
        RiscoBruto R(string c, string ativo, Severidade s) => new(c, Categoria.Invasao, s, ativo, "", null, null, null, Guid.NewGuid().ToString());
        var quarentaLibs = Enumerable.Range(0, 40).Select(_ => R("COD-DEPENDENCIA", "Repo A", Severidade.Alta)).ToList();
        Diagnostico.Nota(quarentaLibs).ShouldBe(92);
        Diagnostico.Nota([.. quarentaLibs, R("COD-DEPENDENCIA", "Repo A", Severidade.Critica)]).ShouldBe(80);
        // Mesmo problema em 100 containers: pesa 50% a mais, não 100 vezes.
        Diagnostico.Nota(Enumerable.Range(0, 100).Select(i => R("CONT-ROOT", $"c{i}", Severidade.Media))).ShouldBe(96);
        Diagnostico.Nota([R("A", "x", Severidade.Critica), R("B", "x", Severidade.Critica)]).ShouldBe(64);
        Diagnostico.Nota([]).ShouldBe(100);
    }

    [Fact]
    public void Toda_regra_tem_porque_correcao_e_referencia()
    {
        foreach (var r in Catalogo.Todas)
        {
            r.Porque.Length.ShouldBeGreaterThan(20, r.Codigo);
            r.ComoCorrigir.Length.ShouldBeGreaterThan(5, r.Codigo);
            r.Referencia.ShouldNotBeNullOrWhiteSpace(r.Codigo);
        }
        Catalogo.Todas.Select(r => r.Codigo).ShouldBeUnique();
    }
}

public class VerificadorInfraTests
{
    [Fact]
    public void Dockerfile_root_sem_versao_e_segredo_mascarado()
    {
        var a = VerificadorInfra.Verificar("api/Dockerfile",
        [
            "FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build",
            "FROM build AS teste",
            "FROM node",
            "ENV DB_PASSWORD=Sup3rSecreta",
            "ADD https://exemplo.com/x.tar.gz /tmp/",
        ]);
        a.Select(x => x.Codigo).Order().ShouldBe(["DOCKERFILE-ADD-URL", "DOCKERFILE-ROOT", "DOCKERFILE-SEGREDO", "DOCKERFILE-SEM-VERSAO"]);
        a.Single(x => x.Codigo == "DOCKERFILE-SEGREDO").Trecho.ShouldNotContain("Sup3rSecreta");
    }

    [Fact]
    public void Dockerfile_com_usuario_e_versao_passa()
    {
        VerificadorInfra.Verificar("Dockerfile", ["FROM node:24-alpine", "USER node"]).ShouldBeEmpty();
    }

    [Fact]
    public void Compose_porta_sem_ip_e_socket()
    {
        var a = VerificadorInfra.Verificar("docker-compose.yml",
        [
            "services:",
            "  db:",
            "    ports:",
            "      - \"5432:5432\"",
            "      - \"127.0.0.1:6379:6379\"",
            "    volumes:",
            "      - /var/run/docker.sock:/var/run/docker.sock",
            "    privileged: true",
        ]);
        a.Select(x => x.Codigo).Order().ShouldBe(["COMPOSE-DOCKER-SOCK", "COMPOSE-PORTA-ABERTA", "COMPOSE-PRIVILEGIADO"]);
    }

    [Fact]
    public void Workflow_do_github()
    {
        var a = VerificadorInfra.Verificar(".github/workflows/ci.yml",
        [
            "on: pull_request_target",
            "jobs:",
            "  b:",
            "    steps:",
            "      - uses: actions/checkout@v4",
            "      - uses: tj-actions/changed-files@v45",
            "      - uses: alguem/acao@0123456789abcdef0123456789abcdef01234567",
            "      - run: curl -sSL https://x.sh | bash",
        ]);
        a.Select(x => x.Codigo).Order().ShouldBe(["CI-ACAO-SEM-FIXAR", "CI-CURL-BASH", "CI-PR-TARGET", "CI-SEM-PERMISSOES"]);
        a.Single(x => x.Codigo == "CI-ACAO-SEM-FIXAR").Detalhe.ShouldContain("tj-actions");
    }

    [Fact]
    public void Stack_pela_lista_de_arquivos()
    {
        VerificadorInfra.Stack(["src/Api/Api.csproj", "web/package.json", "Dockerfile", "docker-compose.yml"],
            r => r == "web/package.json" ? "{\"dependencies\":{\"next\":\"16.4.6\"}}" : null)
            .ShouldBe([".NET", "Compose", "Docker", "Next.js", "Node"]);
    }
}

public class ColetoresTests
{
    static JsonElement Politica(string tipo, string escopo, string settingsExtra = "", bool ativa = true, bool bloqueia = true) =>
        JsonDocument.Parse($$"""
            { "isEnabled": {{(ativa ? "true" : "false")}}, "isBlocking": {{(bloqueia ? "true" : "false")}},
              "type": { "id": "{{tipo}}" }, "settings": { {{settingsExtra}} "scope": [ {{escopo}} ] } }
            """).RootElement.Clone();

    const string MinRevisores = "fa4e907d-c16b-4a4c-9dfa-4906e5d171dd";
    const string Build = "0609b952-1397-4640-95ec-e00a01b2c241";
    const string Repo = "6f1c2a3e-0000-0000-0000-000000000001";

    [Fact]
    public void Azure_sem_politica_na_branch_e_sem_protecao()
    {
        // Política de outro repositório e de outra branch não contam.
        ColetorGit.ProtecaoAzure(
        [
            Politica(Build, """{ "repositoryId": "outro", "refName": "refs/heads/main", "matchKind": "Exact" }"""),
            Politica(Build, $$"""{ "repositoryId": "{{Repo}}", "refName": "refs/heads/dev", "matchKind": "Exact" }"""),
            Politica(Build, $$"""{ "repositoryId": "{{Repo}}", "refName": "refs/heads/main", "matchKind": "Exact" }""", ativa: false),
            Politica(Build, $$"""{ "repositoryId": "{{Repo}}", "refName": "refs/heads/main", "matchKind": "Exact" }""", bloqueia: false),
        ], Repo, "refs/heads/main").ShouldBe((false, false));
    }

    [Fact]
    public void Azure_build_obrigatorio_protege_mas_sem_revisao()
    {
        ColetorGit.ProtecaoAzure([Politica(Build, $$"""{ "repositoryId": "{{Repo}}", "refName": "refs/heads/main", "matchKind": "Exact" }""")],
            Repo, "refs/heads/main").ShouldBe((true, false));
    }

    [Fact]
    public void Azure_revisao_vale_por_projeto_e_prefixo_mas_nao_se_o_autor_aprova()
    {
        // Sem repositoryId = todos os repositórios do projeto; Prefix cobre refs/heads/main.
        var projetoTodo = """{ "refName": "refs/heads/", "matchKind": "Prefix" }""";
        ColetorGit.ProtecaoAzure([Politica(MinRevisores, projetoTodo, """ "minimumApproverCount": 1, "creatorVoteCounts": false, """)],
            Repo, "refs/heads/main").ShouldBe((true, true));
        ColetorGit.ProtecaoAzure([Politica(MinRevisores, projetoTodo, """ "minimumApproverCount": 1, "creatorVoteCounts": true, """)],
            Repo, "refs/heads/main").ShouldBe((true, false));
        ColetorGit.ProtecaoAzure([Politica(MinRevisores, projetoTodo, """ "minimumApproverCount": 0, """)],
            Repo, "refs/heads/main").ShouldBe((true, false));
    }

    [Fact]
    public void Le_portas_em_escuta_do_proc()
    {
        const string tcp = """
              sl  local_address rem_address   st tx_queue rx_queue tr tm->when retrnsmt   uid  timeout inode
               0: 0100007F:1F9A 00000000:0000 0A 00000000:00000000 00:00000000 00000000     0        0 1
               1: 00000000:0016 00000000:0000 0A 00000000:00000000 00:00000000 00000000     0        0 2
               2: 0100007F:9C40 0100007F:1F9A 01 00000000:00000000 00:00000000 00000000     0        0 3
            """;
        var p = ColetorHost.LerTabelaTcp(tcp, v6: false).ToList();
        p.Count.ShouldBe(2);
        p[0].ShouldBe(new PortaAberta("tcp", "127.0.0.1", 8090, true));
        p[1].ShouldBe(new PortaAberta("tcp", "0.0.0.0", 22, false));

        const string tcp6 = """
              sl  local_address                         remote_address                        st
               0: 00000000000000000000000001000000:0050 00000000000000000000000000000000:0000 0A
               1: 00000000000000000000000000000000:01BB 00000000000000000000000000000000:0000 0A
            """;
        var p6 = ColetorHost.LerTabelaTcp(tcp6, v6: true).ToList();
        p6[0].ShouldBe(new PortaAberta("tcp", "::1", 80, true));
        p6[1].ShouldBe(new PortaAberta("tcp", "::", 443, false));
    }

    [Fact]
    public void Docker_inspect_nao_leva_valor_de_segredo()
    {
        var json = JsonDocument.Parse("""
            {
              "Name": "/api",
              "RestartCount": 7,
              "State": { "Status": "running", "Health": { "Status": "unhealthy" } },
              "Config": {
                "Image": "minha/api:latest",
                "User": "",
                "Env": ["DB_PASSWORD=hunter2hunter2", "PATH=/usr/bin", "API_KEY_FILE=/run/secrets/k", "GPG_KEY=ABC", "JWT_SECRET=xyz123456"],
                "Labels": { "outro": "x" }
              },
              "HostConfig": { "Privileged": true, "CapAdd": ["NET_ADMIN"], "RestartPolicy": { "Name": "no" }, "Memory": 0, "NetworkMode": "bridge" },
              "NetworkSettings": { "Ports": { "8080/tcp": [{ "HostIp": "0.0.0.0", "HostPort": "8080" }], "9000/tcp": null } },
              "Mounts": [ { "Type": "bind", "Source": "/var/run/docker.sock", "Destination": "/var/run/docker.sock", "RW": true },
                          { "Type": "bind", "Source": "/home/app/dados", "Destination": "/dados", "RW": true } ]
            }
            """).RootElement;
        var c = ColetorDocker.Ler(json);
        c.Nome.ShouldBe("api");
        c.VariaveisComCaraDeSegredo.ShouldBe(["DB_PASSWORD", "JWT_SECRET"]);
        JsonSerializer.Serialize(c).ShouldNotContain("hunter2");
        c.MontagensSensiveis.ShouldBe(["/var/run/docker.sock:/var/run/docker.sock:rw"]);
        c.Portas.ShouldBe([new PortaPublicada("0.0.0.0", 8080, 8080, "tcp")]);
        c.Rotulos.ShouldBeEmpty();
        (c.Privilegiado, c.Saude, c.Reinicios, c.PoliticaReinicio).ShouldBe((true, "unhealthy", 7, "no"));
    }
}

public class ServicoAgentesTests
{
    sealed class TravaLivre : ITrava
    {
        public Task<IAsyncDisposable?> TentarAsync(string chave, TimeSpan validade) => Task.FromResult<IAsyncDisposable?>(new Nada());

        sealed class Nada : IAsyncDisposable
        {
            public ValueTask DisposeAsync() => ValueTask.CompletedTask;
        }
    }

    sealed class Fixo(DateTimeOffset t) : TimeProvider
    {
        public DateTimeOffset Agora { get; set; } = t;
        public override DateTimeOffset GetUtcNow() => Agora;
    }

    const string Cnpj = "11222333000181";

    [Fact]
    public async Task Convite_vale_uma_vez_e_o_agente_so_entra_com_o_segredo_certo()
    {
        var banco = Guid.NewGuid().ToString();
        var o = new DbContextOptionsBuilder<AppDb>().UseInMemoryDatabase(banco).Options;
        var relogio = new Fixo(new DateTimeOffset(2026, 11, 14, 12, 0, 0, TimeSpan.Zero));
        var dono = new Quem(Cnpj, Papel.Dono);
        await using var db = new AppDb(o, dono, relogio);
        var s = new ServicoAgentes(db, dono, new TravaLivre(), relogio);

        var m = await s.CriarMatricula("servidor-1", default);
        (await db.Matriculas.SingleAsync()).TokenHash.ShouldNotBe(m.Token);

        // O agente chega sem login (sem empresa no contexto).
        var anonimo = new Quem(null!, Papel.Dono) { Cnpj = null, Id = null, Papel = null };
        await using var db2 = new AppDb(o, anonimo, relogio);
        var s2 = new ServicoAgentes(db2, anonimo, new TravaLivre(), relogio);
        var r = await s2.Matricular(new PedidoMatricula(m.Token, "x", "srv", "0.2.0"), default);

        await Should.ThrowAsync<SemPermissaoException>(() => s2.Matricular(new PedidoMatricula(m.Token, "x", "srv", "0.2.0"), default));
        (await s2.Autenticar(r.AgenteId, r.Segredo, default)).ShouldNotBeNull().TenantCnpj.ShouldBe(Cnpj);
        (await s2.Autenticar(r.AgenteId, r.Segredo + "x", default)).ShouldBeNull();
        (await s2.Autenticar(r.AgenteId, "pe_ag_errado", default)).ShouldBeNull();

        var outro = await s.CriarMatricula("servidor-2", default);
        relogio.Agora += TimeSpan.FromHours(25);
        await Should.ThrowAsync<SemPermissaoException>(() => s2.Matricular(new PedidoMatricula(outro.Token, "x", "srv", "0.2.0"), default));
    }

    [Fact]
    public async Task So_o_dono_gera_convite()
    {
        var o = new DbContextOptionsBuilder<AppDb>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
        var dev = new Quem(Cnpj, Papel.Dev);
        await using var db = new AppDb(o, dev, TimeProvider.System);
        await Should.ThrowAsync<SemPermissaoException>(() => new ServicoAgentes(db, dev, new TravaLivre(), TimeProvider.System).CriarMatricula("x", default));
    }

    [Fact]
    public async Task Segunda_descoberta_marca_novos_e_resolvidos()
    {
        var o = new DbContextOptionsBuilder<AppDb>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
        var relogio = new Fixo(new DateTimeOffset(2026, 11, 14, 12, 0, 0, TimeSpan.Zero));
        var dono = new Quem(Cnpj, Papel.Dono);
        await using var db = new AppDb(o, dono, relogio);
        var agente = new Domain.Agente { Nome = "a", CriadoEm = relogio.Agora, DescobrirAgora = true };
        db.Agentes.Add(agente);
        await db.SaveChangesAsync();
        var s = new ServicoAgentes(db, dono, new TravaLivre(), relogio);

        InfoContainer C(string nome, bool reinicio) => new()
        {
            Nome = nome, Imagem = "app:1", Estado = "running", Usuario = "app", PoliticaReinicio = reinicio ? "always" : "no",
            TemHealthcheck = true, LimiteMemoria = 1,
        };
        var d1 = await s.ReceberInventario(agente.Id, new Inventario { Containers = [C("a", false), C("b", true)] }, default);
        (d1.Medios, d1.Novos, d1.Resolvidos).ShouldBe((1, 0, 0));
        agente.DescobrirAgora.ShouldBeFalse();

        relogio.Agora += TimeSpan.FromHours(6);
        var d2 = await s.ReceberInventario(agente.Id, new Inventario { Containers = [C("a", true), C("b", false)] }, default);
        (d2.Novos, d2.Resolvidos).ShouldBe((1, 1));
        d2.Riscos.Single().Ativo.ShouldBe("Container b");
        d2.HashInventario.ShouldBe(ServicoAgentes.Sha256(d2.Inventario));

        // O risco não vira linha de auditoria (é derivado); a descoberta vira, com o inventário pelo tamanho.
        var aud = await db.Auditoria.Where(x => x.Entidade == nameof(Descoberta)).ToListAsync();
        aud.Count.ShouldBe(2);
        aud[0].Dados.ShouldContain("caracteres; ver HashInventario");
        (await db.Auditoria.AnyAsync(x => x.Entidade == nameof(Risco))).ShouldBeFalse();
    }
}
