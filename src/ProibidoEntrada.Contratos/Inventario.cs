using ProibidoEntrada.Domain;

namespace ProibidoEntrada.Contratos;

// O que o agente instalado no cliente manda para o painel.
// Regra de ouro: só fatos. Nenhum valor de segredo, nenhum código-fonte, nenhum token de acesso.
// O agente decide o que coletar; o painel decide o que é risco (as regras ficam num lugar só).

public sealed record PedidoMatricula(string Token, string Nome, string Host, string Versao);

public sealed record RespostaMatricula(Guid AgenteId, string Segredo);

public sealed record Batida(string Versao);

public sealed record RespostaBatida(bool DescobrirAgora, int IntervaloBatidaSegundos, int IntervaloDescobertaMinutos);

public sealed record Inventario
{
    /// <summary>Versão do formato. O painel recusa formato que não conhece.</summary>
    public int Formato { get; init; } = 1;
    public DateTimeOffset ColetadoEm { get; init; }
    public string VersaoAgente { get; init; } = "";
    public InfoHost? Host { get; init; }
    public List<InfoContainer> Containers { get; init; } = [];
    public List<InfoRepositorio> Repositorios { get; init; } = [];
    public List<InfoCertificado> Certificados { get; init; } = [];
    public List<InfoContaGit> ContasGit { get; init; } = [];
    /// <summary>O que o agente tentou ler e não conseguiu (permissão, serviço fora). Vira aviso, não risco.</summary>
    public List<string> Avisos { get; init; } = [];
}

public sealed record InfoHost
{
    public string Nome { get; init; } = "";
    public string? Sistema { get; init; }
    public string? Kernel { get; init; }
    public double? HorasLigado { get; init; }
    public List<PortaAberta> Portas { get; init; } = [];
    public InfoSsh? Ssh { get; init; }
    public InfoFirewall Firewall { get; init; } = new();
    public bool? AtualizacaoAutomatica { get; init; }
    public List<InfoDisco> Discos { get; init; } = [];
    /// <summary>Linhas de agendamento (cron, systemd timer) que parecem backup: só o comando, sem argumento secreto.</summary>
    public List<string> AgendamentosBackup { get; init; } = [];
    public bool DockerEncontrado { get; init; }
}

public sealed record PortaAberta(string Protocolo, string Endereco, int Porta, bool SoLocal);

public sealed record InfoSsh
{
    public bool Lido { get; init; }
    public string? PermitRootLogin { get; init; }
    public string? PasswordAuthentication { get; init; }
    public string? KbdInteractiveAuthentication { get; init; }
    public int? Porta { get; init; }
    public int? MaxAuthTries { get; init; }
}

public sealed record InfoFirewall
{
    /// <summary>ufw, firewalld, nftables ou null quando não achou nenhum.</summary>
    public string? Ferramenta { get; init; }
    public bool? Ativo { get; init; }
}

public sealed record InfoDisco(string Ponto, long TotalBytes, long LivreBytes);

public sealed record InfoContainer
{
    public string Nome { get; init; } = "";
    public string Imagem { get; init; } = "";
    public string Estado { get; init; } = "";
    /// <summary>healthy, unhealthy, starting ou null sem healthcheck.</summary>
    public string? Saude { get; init; }
    public string? Usuario { get; init; }
    public bool Privilegiado { get; init; }
    public List<string> CapacidadesExtras { get; init; } = [];
    public List<PortaPublicada> Portas { get; init; } = [];
    public string? PoliticaReinicio { get; init; }
    public bool TemHealthcheck { get; init; }
    public long LimiteMemoria { get; init; }
    public bool RaizSomenteLeitura { get; init; }
    public bool SemNovosPrivilegios { get; init; }
    public bool RedeDoHost { get; init; }
    public bool PidDoHost { get; init; }
    /// <summary>Montagens perigosas (socket do Docker, raiz do host, /etc) com o modo (ro/rw).</summary>
    public List<string> MontagensSensiveis { get; init; } = [];
    /// <summary>Só o NOME das variáveis que parecem segredo. O valor nunca sai da máquina.</summary>
    public List<string> VariaveisComCaraDeSegredo { get; init; } = [];
    public int Reinicios { get; init; }
    public Dictionary<string, string> Rotulos { get; init; } = [];
}

public sealed record PortaPublicada(string IpHost, int PortaHost, int PortaContainer, string Protocolo);

public sealed record InfoRepositorio
{
    public string Caminho { get; init; } = "";
    /// <summary>Endereço remoto sem usuário e senha.</summary>
    public string? Remoto { get; init; }
    public string? Provedor { get; init; }
    /// <summary>Arquivos de pipeline encontrados (.gitlab-ci.yml, .github/workflows/*, azure-pipelines.yml…).</summary>
    public List<string> Pipelines { get; init; } = [];
    public List<string> Stack { get; init; } = [];
    public int ArquivosLidos { get; init; }
    public List<AchadoRepositorio> Achados { get; init; } = [];
}

/// <summary>Achado no repositório, com o trecho já mascarado. Codigo aponta para o catálogo do painel.</summary>
public sealed record AchadoRepositorio(string Codigo, Severidade Severidade, string Arquivo, int? Linha, string Trecho, string Detalhe, string ImpressaoDigital);

public sealed record InfoCertificado
{
    public string Alvo { get; init; } = "";
    public bool Conectou { get; init; }
    public string? Erro { get; init; }
    public DateTimeOffset? ValidoAte { get; init; }
    public string? Emissor { get; init; }
    public string? Protocolo { get; init; }
    public bool? CadeiaValida { get; init; }
}

public sealed record InfoContaGit
{
    public string Provedor { get; init; } = "";
    public string Conta { get; init; } = "";
    public bool Conectou { get; init; }
    public string? Erro { get; init; }
    public List<InfoRepoRemoto> Repos { get; init; } = [];
}

public sealed record InfoRepoRemoto
{
    public string Nome { get; init; } = "";
    public bool Publico { get; init; }
    public bool Arquivado { get; init; }
    public string? BranchPadrao { get; init; }
    /// <summary>null quando o token não tem permissão para ler a proteção.</summary>
    public bool? BranchProtegida { get; init; }
    public bool? ExigeRevisao { get; init; }
    public bool? PermiteForcePush { get; init; }
    public DateTimeOffset? UltimoPush { get; init; }
    /// <summary>
    /// Linhas do registro da esteira (branch auditoria, auditoria/AAAA.jsonl), como estão lá: cada merge em
    /// dev/hml/main com tarefa, dev, tempos e voltas. Só metadado de entrega, nenhum código-fonte.
    /// </summary>
    public List<string> Auditoria { get; init; } = [];
    /// <summary>
    /// Arquivos que orientam a IA no repositório (CLAUDE.md, AGENTS.md, .claude/skills/x, .github/copilot-instructions.md,
    /// .cursor/rules/x...). Só o caminho, nunca o conteúdo.
    /// </summary>
    public List<string> Governanca { get; init; } = [];
}
