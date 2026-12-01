using System.Security.Cryptography;
using System.Text;
using ProibidoEntrada.Contratos;
using ProibidoEntrada.Domain;

namespace ProibidoEntrada.Application;

public sealed record RiscoBruto(
    string Codigo,
    Categoria Categoria,
    Severidade Severidade,
    string Ativo,
    string Detalhe,
    string? Arquivo,
    int? Linha,
    string? Trecho,
    string ImpressaoDigital);

public sealed record ResultadoDiagnostico(IReadOnlyList<RiscoBruto> Riscos, IReadOnlyList<string> Avisos, int Nota);

/// <summary>
/// Transforma o inventário (só fatos) em riscos. Sem modelo de linguagem: o mesmo inventário
/// dá sempre o mesmo diagnóstico, e cada risco aponta para uma regra do <see cref="Catalogo"/>.
/// </summary>
public static class Diagnostico
{
    /// <summary>Rótulo que os containers do próprio agente levam. Só vale junto com a imagem certa e montagem somente leitura.</summary>
    public const string RotuloPapel = Codigos.RotuloPapel;

    static readonly HashSet<int> PortasDeBanco =
        [5432, 3306, 1433, 6379, 27017, 9200, 9300, 11211, 2375, 2376, 5984, 8086, 15672, 5672, 2379, 9042];

    static readonly HashSet<int> PortasPublicasNormais = [22, 80, 443];

    static readonly string[] ImagensDeBanco = ["postgres", "mysql", "mariadb", "mongo", "timescale", "pgvector", "postgis", "mssql"];

    static readonly string[] SinaisDeBackup =
        ["backup", "restic", "borg", "pgbackrest", "barman", "wal-g", "walg", "velero", "duplicati", "kopia", "pg_dump", "pg_basebackup", "mysqldump", "mongodump"];

    static readonly HashSet<string> CapacidadesPerigosas =
        new(StringComparer.OrdinalIgnoreCase) { "ALL", "SYS_ADMIN", "NET_ADMIN", "SYS_PTRACE", "SYS_MODULE", "DAC_READ_SEARCH", "SYS_RAWIO" };

    public static ResultadoDiagnostico Avaliar(Inventario inv, DateTimeOffset agora)
    {
        var riscos = new List<RiscoBruto>();
        var avisos = new List<string>(inv.Avisos);

        void Add(string codigo, string ativo, string detalhe, string chave, Severidade? sev = null,
            string? arquivo = null, int? linha = null, string? trecho = null)
        {
            var regra = Catalogo.Regra(codigo);
            riscos.Add(new RiscoBruto(codigo, regra.Categoria, sev ?? regra.Padrao, ativo, detalhe, arquivo, linha, trecho,
                Hash($"{codigo}|{ativo}|{chave}")));
        }

        var portasDeContainer = inv.Containers.SelectMany(c => c.Portas).Select(p => p.PortaHost).ToHashSet();

        // ---------- Servidor ----------
        if (inv.Host is { } h)
        {
            var srv = $"Servidor {h.Nome}";
            var expostas = h.Portas.Where(p => !p.SoLocal).DistinctBy(p => (p.Protocolo, p.Porta)).ToList();

            foreach (var p in expostas.Where(p => p.Protocolo == "tcp" && !portasDeContainer.Contains(p.Porta)))
            {
                if (PortasDeBanco.Contains(p.Porta))
                    Add("HOST-BANCO-EXPOSTO", srv, $"Porta {p.Porta}/tcp escutando em {p.Endereco}.", p.Porta.ToString());
                else if (!PortasPublicasNormais.Contains(p.Porta) && (h.Ssh?.Porta ?? 22) != p.Porta)
                    Add("HOST-PORTA-EXPOSTA", srv, $"Porta {p.Porta}/tcp escutando em {p.Endereco}.", p.Porta.ToString());
            }

            if (h.Firewall.Ativo == false || (h.Firewall.Ativo is null && h.Firewall.Ferramenta is null))
            {
                if (expostas.Count > 0)
                    Add("HOST-SEM-FIREWALL", srv,
                        h.Firewall.Ferramenta is { } f
                            ? $"{f} instalado mas desligado; {expostas.Count} porta(s) escutando para fora."
                            : $"Nenhum firewall encontrado (ufw, firewalld, nftables); {expostas.Count} porta(s) escutando para fora.",
                        "firewall");
            }

            if (h.Ssh is { Lido: true } ssh)
            {
                if (Sim(ssh.PermitRootLogin))
                    Add("HOST-SSH-ROOT", srv, $"PermitRootLogin {ssh.PermitRootLogin}.", "root");
                if (ssh.PasswordAuthentication is null || Sim(ssh.PasswordAuthentication))
                    Add("HOST-SSH-SENHA", srv,
                        ssh.PasswordAuthentication is null
                            ? "PasswordAuthentication não declarado: o padrão do OpenSSH é yes."
                            : $"PasswordAuthentication {ssh.PasswordAuthentication}.", "senha");
                if (ssh.MaxAuthTries is null or > 4)
                    Add("HOST-SSH-TENTATIVAS", srv, $"MaxAuthTries {(ssh.MaxAuthTries?.ToString() ?? "não declarado (padrão 6)")}.", "tentativas");
            }
            else if (h.Portas.Any(p => p.Porta == 22 && !p.SoLocal))
            {
                avisos.Add("A porta 22 está aberta, mas o agente não conseguiu ler a configuração do SSH.");
            }

            if (h.AtualizacaoAutomatica == false)
                Add("HOST-SEM-ATUALIZACAO", srv, "unattended-upgrades desligado ou não instalado.", "atualizacao");

            foreach (var d in h.Discos.Where(d => d.TotalBytes > 0))
            {
                var uso = 100.0 * (d.TotalBytes - d.LivreBytes) / d.TotalBytes;
                if (uso >= 85)
                    Add("HOST-DISCO-CHEIO", srv, $"{d.Ponto} com {uso:0}% usado ({Gb(d.LivreBytes)} livres de {Gb(d.TotalBytes)}).",
                        d.Ponto, uso >= 95 ? Severidade.Critica : Severidade.Alta);
            }
        }

        // ---------- Containers ----------
        foreach (var c in inv.Containers)
        {
            var ativo = $"Container {c.Nome}";
            var rodando = c.Estado is "running" or "restarting";
            var doAgente = EhDoAgente(c);
            if (doAgente)
                avisos.Add($"{c.Nome}: componente do proibido-ENTRADA, conferido e fora da nota (montagens somente leitura, sem porta publicada).");

            if (c.Privilegiado)
                Add("CONT-PRIVILEGIADO", ativo, "privileged: true.", "privileged");
            foreach (var m in c.MontagensSensiveis)
            {
                if (doAgente)
                    continue;
                if (m.Contains("docker.sock", StringComparison.Ordinal))
                    Add("CONT-DOCKER-SOCK", ativo, $"Monta {m}.", m);
                else
                    Add("CONT-RAIZ-DO-HOST", ativo, $"Monta {m}.", m);
            }
            foreach (var cap in c.CapacidadesExtras.Where(CapacidadesPerigosas.Contains))
                Add("CONT-CAPACIDADE-EXTRA", ativo, $"cap_add: {cap}.", cap);
            if (c.RedeDoHost && !doAgente)
                Add("CONT-REDE-DO-HOST", ativo, "network_mode: host.", "host-net");
            if (c.PidDoHost)
                Add("CONT-PID-DO-HOST", ativo, "pid: host.", "host-pid");

            var publicas = c.Portas.Where(p => p.IpHost is "" or "0.0.0.0" or "::").DistinctBy(p => p.PortaHost).ToList();
            foreach (var p in publicas)
            {
                var banco = PortasDeBanco.Contains(p.PortaContainer) || PortasDeBanco.Contains(p.PortaHost) || EhBanco(c.Imagem);
                Add("CONT-PORTA-PUBLICA", ativo, $"Porta {p.PortaHost}→{p.PortaContainer}/{p.Protocolo} publicada em todas as interfaces.",
                    p.PortaHost.ToString(), banco ? Severidade.Critica : null);
            }

            if (!doAgente && (string.IsNullOrEmpty(c.Usuario) || c.Usuario is "root" or "0" or "0:0"))
                Add("CONT-ROOT", ativo, string.IsNullOrEmpty(c.Usuario) ? "Sem usuário definido (root)." : $"user: {c.Usuario}.", "root",
                    publicas.Count > 0 ? Severidade.Alta : null);
            if (c.VariaveisComCaraDeSegredo.Count > 0)
                Add("CONT-SEGREDO-EM-VARIAVEL", ativo, "Variáveis: " + string.Join(", ", c.VariaveisComCaraDeSegredo.Order()) + " (só o nome; o valor não saiu da máquina).",
                    string.Join(",", c.VariaveisComCaraDeSegredo.Order()));
            if (c.PoliticaReinicio is null or "" or "no")
                Add("CONT-SEM-REINICIO", ativo, "restart: no.", "restart");
            if (c.LimiteMemoria <= 0)
                Add("CONT-SEM-LIMITE-MEMORIA", ativo, "Sem mem_limit.", "mem");
            if (!c.TemHealthcheck)
                Add("CONT-SEM-HEALTHCHECK", ativo, "Sem healthcheck.", "health");
            if (rodando && c.Saude == "unhealthy")
                Add("CONT-NAO-SAUDAVEL", ativo, "Healthcheck: unhealthy.", "unhealthy");
            if (c.Estado == "restarting" || c.Reinicios >= 5)
                Add("CONT-REINICIANDO", ativo, $"{c.Reinicios} reinício(s), estado {c.Estado}.", "restarting");
            if (SemVersao(c.Imagem))
                Add("CONT-IMAGEM-SEM-VERSAO", ativo, $"Imagem {c.Imagem}.", "tag");
        }

        // ---------- Backup ----------
        var temBackup = (inv.Host?.AgendamentosBackup.Count ?? 0) > 0
            || inv.Containers.Any(c => SinaisDeBackup.Any(s => c.Nome.Contains(s, StringComparison.OrdinalIgnoreCase)
                                                              || c.Imagem.Contains(s, StringComparison.OrdinalIgnoreCase)));
        if (!temBackup)
        {
            foreach (var c in inv.Containers.Where(c => c.Estado == "running" && EhBanco(c.Imagem)))
                Add("BKP-NENHUM", $"Container {c.Nome}", $"Banco {c.Imagem} sem agendamento nem container de backup encontrado.", "backup");
        }

        // ---------- Certificados ----------
        foreach (var cert in inv.Certificados)
        {
            var ativo = $"Certificado {cert.Alvo}";
            if (!cert.Conectou)
            {
                avisos.Add($"{cert.Alvo}: não conectou ({cert.Erro ?? "sem resposta"}).");
                continue;
            }
            if (cert.ValidoAte is { } ate)
            {
                var dias = (ate - agora).TotalDays;
                if (dias < 0)
                    Add("CERT-VENCIDO", ativo, $"Venceu em {ate:dd/MM/yyyy}.", "validade");
                else if (dias < 30)
                    Add("CERT-VENCENDO", ativo, $"Vence em {ate:dd/MM/yyyy} ({Math.Floor(dias)} dias).", "validade",
                        dias < 14 ? Severidade.Alta : Severidade.Media);
            }
            if (cert.CadeiaValida == false)
                Add("CERT-CADEIA-INVALIDA", ativo, $"Emissor {cert.Emissor ?? "?"}: a cadeia não valida.", "cadeia");
            if (cert.Protocolo is "Tls" or "Tls11" or "Ssl3" or "Ssl2")
                Add("CERT-TLS-ANTIGO", ativo, $"Negociou {cert.Protocolo}.", "protocolo");
        }

        // ---------- Contas no GitHub, GitLab, Azure ----------
        foreach (var conta in inv.ContasGit)
        {
            if (!conta.Conectou)
            {
                avisos.Add($"{conta.Provedor} ({conta.Conta}): não conectou ({conta.Erro ?? "sem resposta"}).");
                continue;
            }
            foreach (var r in conta.Repos.Where(r => !r.Arquivado))
            {
                var ativo = $"{conta.Provedor} {r.Nome}";
                if (r.Publico)
                    Add("GIT-PUBLICO", ativo, "Visibilidade pública.", "publico");
                if (r.BranchProtegida == false)
                    Add("GIT-BRANCH-SEM-PROTECAO", ativo, $"Branch {r.BranchPadrao ?? "principal"} sem proteção.", "protecao");
                else if (r.BranchProtegida == true && r.ExigeRevisao == false)
                    Add("GIT-SEM-REVISAO", ativo, $"Branch {r.BranchPadrao ?? "principal"} protegida, mas sem aprovação obrigatória.", "revisao");
                if (r.PermiteForcePush == true)
                    Add("GIT-FORCE-PUSH", ativo, $"Branch {r.BranchPadrao ?? "principal"} aceita force push.", "forcepush");
                if (r.BranchProtegida is null)
                    avisos.Add($"{ativo}: o token não tem permissão para ler a proteção da branch.");
            }
        }

        // ---------- Repositórios (código) ----------
        foreach (var repo in inv.Repositorios)
        {
            var ativo = $"Repositório {repo.Caminho}";
            if (repo.Pipelines.Count == 0)
                Add("REPO-SEM-ESTEIRA", ativo, "Nenhum arquivo de pipeline (.gitlab-ci.yml, .github/workflows, azure-pipelines.yml, bitbucket-pipelines.yml).", "esteira");
            foreach (var a in repo.Achados)
                Add(a.Codigo, ativo, a.Detalhe, a.ImpressaoDigital, a.Severidade, a.Arquivo, a.Linha, a.Trecho);
        }

        // Mesmo risco duas vezes no mesmo ativo conta uma vez.
        riscos = riscos.DistinctBy(r => r.ImpressaoDigital).ToList();
        return new ResultadoDiagnostico(riscos, avisos.Distinct().ToList(), Nota(riscos));
    }

    /// <summary>
    /// Nota de 0 a 100. Cada tipo de problema (regra) tira uma fração da nota, pela maior severidade:
    /// crítico 20%, alto 8%, médio 3%, baixo 1%. Espalhado em vários ativos pesa até 50% a mais.
    /// Assim 40 bibliotecas vulneráveis não zeram a nota sozinhas, e corrigir um tipo de problema
    /// sempre aparece na nota.
    /// </summary>
    public static int Nota(IEnumerable<RiscoBruto> riscos)
    {
        var fator = 1.0;
        foreach (var g in riscos.GroupBy(r => r.Codigo))
        {
            var p = g.Max(r => r.Severidade) switch
            {
                Severidade.Critica => 0.20,
                Severidade.Alta => 0.08,
                Severidade.Media => 0.03,
                _ => 0.01,
            };
            var ativos = g.Select(r => r.Ativo).Distinct().Count();
            fator *= 1 - p * Math.Min(1.5, 1 + Math.Log10(ativos) / 2);
        }
        return (int)Math.Round(100 * fator);
    }

    static bool EhDoAgente(InfoContainer c) =>
        c.Rotulos.TryGetValue(RotuloPapel, out var papel)
        && (papel == "agente" && c.Imagem.Contains("proibido-entrada-agente", StringComparison.Ordinal)
            || papel == "proxy-docker" && c.Imagem.StartsWith("tecnativa/docker-socket-proxy", StringComparison.Ordinal))
        && c.MontagensSensiveis.All(m => m.EndsWith(":ro", StringComparison.Ordinal))
        && c.Portas.Count == 0
        && !c.Privilegiado;

    static bool Sim(string? v) => v is not null && v.Trim().Equals("yes", StringComparison.OrdinalIgnoreCase);

    static bool EhBanco(string imagem) =>
        ImagensDeBanco.Any(b => NomeDaImagem(imagem).Contains(b, StringComparison.OrdinalIgnoreCase));

    static string NomeDaImagem(string imagem)
    {
        var semDigest = imagem.Split('@')[0];
        var ultimo = semDigest.LastIndexOf('/');
        var nome = ultimo >= 0 ? semDigest[(ultimo + 1)..] : semDigest;
        return nome.Split(':')[0];
    }

    static bool SemVersao(string imagem)
    {
        if (imagem.Contains('@'))
            return false;
        var ultimo = imagem[(imagem.LastIndexOf('/') + 1)..];
        return !ultimo.Contains(':') || ultimo.EndsWith(":latest", StringComparison.Ordinal);
    }

    static string Gb(long b) => $"{b / 1024d / 1024 / 1024:0.#} GB";

    static string Hash(string s) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(s)))[..40];
}
