namespace ProibidoEntrada.Domain;

/// <summary>Tudo que pertence a uma empresa do ecossistema. O tenant é o CNPJ, como em public.empresas do ZEST.</summary>
public interface IDoTenant
{
    string TenantCnpj { get; set; }
}

/// <summary>TechLead e Gestor acompanham as entregas e recebem o aviso quando uma tarefa volta demais.</summary>
public enum Papel { Dono, Qa, Dev, Auditor, TechLead, Gestor }

/// <summary>Observação registra tudo e não barra; Barrar trava a entrada com achado crítico ou alto sem exceção válida.</summary>
public enum ModoPortao { Observacao, Barrar }

public enum Severidade { Baixa, Media, Alta, Critica }

public enum RegraSeguranca { Segredo, ArquivoSensivel, DadoPessoalEmLog, SqliteProibido, Dependencia }

public enum StatusVerificacao { EmAndamento, Concluida, Falhou }

public enum ResultadoPortao { Passou, Barrou, SoObservou }

public enum StatusCaso { NaoExecutado, Aprovado, Reprovado, Bloqueado, FalhaDoTeste }

public enum ResultadoExecucao { Passou, Falhou, Bloqueado }

/// <summary>Normal é a rodada do caso; Triagem são as 3 repetições depois de uma falha; Reteste são as 3 que liberam o fechamento do Defeito.</summary>
public enum TipoExecucao { Normal, Triagem, Reteste }

public enum StatusDefeito { Rascunho, Aberto, CorrigidoPeloDev, Fechado, Descartado }

public sealed class Empresa
{
    public string Cnpj { get; set; } = "";
    public string Nome { get; set; } = "";
    public DateTimeOffset CriadoEm { get; set; }
}

public sealed class Usuario : IDoTenant
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public string TenantCnpj { get; set; } = "";
    public string Nome { get; set; } = "";
    public string Email { get; set; } = "";
    public string SenhaHash { get; set; } = "";
    public Papel Papel { get; set; }
    public bool Ativo { get; set; } = true;
    public DateTimeOffset CriadoEm { get; set; }
}

public sealed class Projeto : IDoTenant
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public string TenantCnpj { get; set; } = "";
    public string Nome { get; set; } = "";
    public string? Descricao { get; set; }
    /// <summary>Pasta do repositório que a verificação lê (somente leitura).</summary>
    public string CaminhoRepositorio { get; set; } = "";
    public ModoPortao ModoPortao { get; set; } = ModoPortao.Observacao;
    public DateTimeOffset CriadoEm { get; set; }
}

public sealed class Verificacao : IDoTenant
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public string TenantCnpj { get; set; } = "";
    public Guid ProjetoId { get; set; }
    public Guid? IniciadaPor { get; set; }
    public DateTimeOffset IniciadaEm { get; set; }
    public DateTimeOffset? ConcluidaEm { get; set; }
    public StatusVerificacao Status { get; set; }
    public ModoPortao ModoNaHora { get; set; }
    public ResultadoPortao? Portao { get; set; }
    public int ArquivosLidos { get; set; }
    public int Criticos { get; set; }
    public int Altos { get; set; }
    public int Medios { get; set; }
    public int Baixos { get; set; }
    /// <summary>Quantos achados barrariam se o projeto estivesse em modo Barrar.</summary>
    public int BarrariaSeAtivo { get; set; }
    public int CobertosPorExcecao { get; set; }
    /// <summary>SHA-256 do pacote de evidência (achados em JSON canônico), para conferir integridade depois.</summary>
    public string? HashEvidencia { get; set; }
    public string? Erro { get; set; }
    public List<Achado> Achados { get; set; } = [];
}

public sealed class Achado : IDoTenant
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public string TenantCnpj { get; set; } = "";
    public Guid VerificacaoId { get; set; }
    public RegraSeguranca Regra { get; set; }
    public Severidade Severidade { get; set; }
    public string Arquivo { get; set; } = "";
    public int? Linha { get; set; }
    /// <summary>Trecho já mascarado: o segredo nunca é gravado.</summary>
    public string Trecho { get; set; } = "";
    public string Descricao { get; set; } = "";
    public bool TemCorrecao { get; set; }
    /// <summary>Identifica o mesmo achado entre verificações (não depende da linha).</summary>
    public string ImpressaoDigital { get; set; } = "";
    public bool CobertoPorExcecao { get; set; }
}

/// <summary>Deixar passar um achado exige justificativa, responsável, aprovação, chamado e data de validade.</summary>
public sealed class Excecao : IDoTenant
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public string TenantCnpj { get; set; } = "";
    public Guid ProjetoId { get; set; }
    public string ImpressaoDigital { get; set; } = "";
    public string Resumo { get; set; } = "";
    public string Justificativa { get; set; } = "";
    public string Responsavel { get; set; } = "";
    public string Chamado { get; set; } = "";
    public Guid AprovadaPor { get; set; }
    public DateTimeOffset AprovadaEm { get; set; }
    public DateOnly ValidaAte { get; set; }
    public bool Revogada { get; set; }

    public bool ValeEm(DateOnly dia) => !Revogada && dia <= ValidaAte;
}

public sealed class Historia : IDoTenant
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public string TenantCnpj { get; set; } = "";
    public Guid ProjetoId { get; set; }
    public string Codigo { get; set; } = "";
    public string Titulo { get; set; } = "";
    public string? Descricao { get; set; }
    public string? CriteriosAceite { get; set; }
    public DateTimeOffset CriadoEm { get; set; }
    public List<CasoTeste> Casos { get; set; } = [];
}

public sealed class CasoTeste : IDoTenant
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public string TenantCnpj { get; set; } = "";
    public Guid HistoriaId { get; set; }
    public string Titulo { get; set; } = "";
    public string? Passos { get; set; }
    public string? ResultadoEsperado { get; set; }
    public StatusCaso Status { get; set; } = StatusCaso.NaoExecutado;
    public bool NaRegressao { get; set; }
    public DateTimeOffset CriadoEm { get; set; }
    public List<Execucao> Execucoes { get; set; } = [];
}

public sealed class Execucao : IDoTenant
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public string TenantCnpj { get; set; } = "";
    public Guid CasoId { get; set; }
    public TipoExecucao Tipo { get; set; }
    public ResultadoExecucao Resultado { get; set; }
    public string? Observacao { get; set; }
    public string? Evidencia { get; set; }
    public Guid ExecutadaPor { get; set; }
    public DateTimeOffset Em { get; set; }
}

public sealed class Defeito : IDoTenant
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public string TenantCnpj { get; set; } = "";
    public Guid HistoriaId { get; set; }
    /// <summary>Caso que reproduz o defeito. Achado da exploração nasce sem caso; para fechar, precisa de um caso para o reteste.</summary>
    public Guid? CasoId { get; set; }
    public bool DaExploracao { get; set; }
    public string Titulo { get; set; } = "";
    public string? Descricao { get; set; }
    public Severidade Severidade { get; set; } = Severidade.Media;
    public StatusDefeito Status { get; set; } = StatusDefeito.Rascunho;
    public DateTimeOffset CriadoEm { get; set; }
    public Guid? PublicadoPor { get; set; }
    public DateTimeOffset? PublicadoEm { get; set; }
    public DateTimeOffset? CorrigidoEm { get; set; }
    public DateTimeOffset? FechadoEm { get; set; }
    public Guid? FechadoPor { get; set; }
}

/// <summary>Linha de auditoria: cada gravação fica registrada e encadeada por hash (adulteração aparece na conferência).</summary>
public sealed class RegistroAuditoria
{
    public long Id { get; set; }
    public string TenantCnpj { get; set; } = "";
    public Guid? UsuarioId { get; set; }
    public string Acao { get; set; } = "";
    public string Entidade { get; set; } = "";
    public string EntidadeId { get; set; } = "";
    public string Dados { get; set; } = "{}";
    public DateTimeOffset Em { get; set; }
    public string HashAnterior { get; set; } = "";
    public string Hash { get; set; } = "";
}

// ---------- Infraestrutura: agente instalado no cliente, descoberta e diagnóstico ----------

/// <summary>O que o risco ameaça: invasão, queda do serviço, vazamento de dado ou perda de dado.</summary>
public enum Categoria { Invasao, Queda, Vazamento, Perda }

/// <summary>
/// Agente que o cliente instala na infra dele. Ele chama o painel (nunca o contrário: não abre porta de entrada)
/// e se identifica com um segredo de 256 bits, guardado aqui só como SHA-256.
/// </summary>
public sealed class Agente : IDoTenant
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public string TenantCnpj { get; set; } = "";
    public string Nome { get; set; } = "";
    public string Host { get; set; } = "";
    public string Versao { get; set; } = "";
    public string SegredoHash { get; set; } = "";
    public DateTimeOffset CriadoEm { get; set; }
    public DateTimeOffset? UltimaDescoberta { get; set; }
    /// <summary>Pedido de descoberta feito no painel; o agente pega na próxima batida.</summary>
    public bool DescobrirAgora { get; set; }
    public bool Revogado { get; set; }
}

/// <summary>Convite de uso único para instalar um agente. Vale 24 horas; só o hash fica gravado.</summary>
public sealed class Matricula : IDoTenant
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public string TenantCnpj { get; set; } = "";
    public string TokenHash { get; set; } = "";
    public string Nome { get; set; } = "";
    public Guid CriadaPor { get; set; }
    public DateTimeOffset CriadaEm { get; set; }
    public DateTimeOffset ExpiraEm { get; set; }
    public DateTimeOffset? UsadaEm { get; set; }
    public Guid? AgenteId { get; set; }
}

/// <summary>Um inventário recebido do agente e o diagnóstico feito sobre ele.</summary>
public sealed class Descoberta : IDoTenant
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public string TenantCnpj { get; set; } = "";
    public Guid AgenteId { get; set; }
    public DateTimeOffset RecebidaEm { get; set; }
    public DateTimeOffset ColetadaEm { get; set; }
    /// <summary>Inventário em JSON, como chegou. Texto (não jsonb) para o hash conferir.</summary>
    public string Inventario { get; set; } = "{}";
    public string HashInventario { get; set; } = "";
    public string Avisos { get; set; } = "[]";
    public int Nota { get; set; }
    public int Criticos { get; set; }
    public int Altos { get; set; }
    public int Medios { get; set; }
    public int Baixos { get; set; }
    public int Novos { get; set; }
    public int Resolvidos { get; set; }
    public List<Risco> Riscos { get; set; } = [];
}

/// <summary>Risco encontrado numa descoberta. Título, porquê e correção vêm do catálogo pelo Código.</summary>
public sealed class Risco : IDoTenant
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public string TenantCnpj { get; set; } = "";
    public Guid DescobertaId { get; set; }
    public string Codigo { get; set; } = "";
    public Categoria Categoria { get; set; }
    public Severidade Severidade { get; set; }
    public string Ativo { get; set; } = "";
    public string Detalhe { get; set; } = "";
    public string? Arquivo { get; set; }
    public int? Linha { get; set; }
    /// <summary>Trecho já mascarado pelo agente.</summary>
    public string? Trecho { get; set; }
    public string ImpressaoDigital { get; set; } = "";
    /// <summary>Não estava na descoberta anterior do mesmo agente.</summary>
    public bool Novo { get; set; }
}

// ---------- Entrega: cada merge em dev/hml/main, lido do registro da esteira ----------

/// <summary>
/// Uma linha do registro da esteira (branch auditoria). O agente traz as linhas; o painel guarda cada uma uma vez
/// (pelo hash da própria linha) e calcula tempos, voltas e métricas DORA a partir delas.
/// </summary>
public sealed class EventoEntrega : IDoTenant
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public string TenantCnpj { get; set; } = "";
    /// <summary>dono/repositorio no provedor.</summary>
    public string Repositorio { get; set; } = "";
    /// <summary>Hash que a esteira gravou na linha (encadeado com a anterior).</summary>
    public string Hash { get; set; } = "";
    public string Ambiente { get; set; } = "";
    public string Commit { get; set; } = "";
    public DateTimeOffset Quando { get; set; }
    public int? Pr { get; set; }
    public string? Titulo { get; set; }
    public string? Autor { get; set; }
    public string? Quem { get; set; }
    public string? Origem { get; set; }
    public string? Tarefa { get; set; }
    public string? Dev { get; set; }
    public string? Tipo { get; set; }
    public DateTimeOffset? PrAbertoEm { get; set; }
    public DateTimeOffset? PrimeiroCommitEm { get; set; }
    public int EsteiraFalhas { get; set; }
    public bool Excecao { get; set; }
    /// <summary>Tarefas que chegaram no ambiente com este merge, separadas por vírgula.</summary>
    public string Chegaram { get; set; } = "";
    public DateTimeOffset RecebidoEm { get; set; }
}


/// <summary>
/// Chave que a máquina do dev usa para mandar o resumo das sessões de IA (Claude Code, Copilot, Cursor...).
/// Só abre a rota de receber sessão; não abre tela nenhuma. Guardada só como SHA-256.
/// </summary>
public sealed class ChaveIa : IDoTenant
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public string TenantCnpj { get; set; } = "";
    /// <summary>Login do dev, o mesmo do nome da branch (fix/&lt;dev&gt;/&lt;tarefa&gt;).</summary>
    public string Dev { get; set; } = "";
    public string SegredoHash { get; set; } = "";
    public Guid CriadaPor { get; set; }
    public DateTimeOffset CriadaEm { get; set; }
    public DateTimeOffset? UsadaEm { get; set; }
    public bool Revogada { get; set; }
}

/// <summary>
/// Uma sessão de IA, resumida na máquina do dev. Vem só número: tokens, tempo e contagens.
/// O texto dos prompts e o código nunca saem da máquina.
/// </summary>
public sealed class SessaoIa : IDoTenant
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public string TenantCnpj { get; set; } = "";
    public Guid ChaveId { get; set; }
    public string Ferramenta { get; set; } = "";
    public string SessaoId { get; set; } = "";
    public string Dev { get; set; } = "";
    public string? Repositorio { get; set; }
    public string? Branch { get; set; }
    public string? Tarefa { get; set; }
    /// <summary>Modelo com mais tokens de saída; os demais ficam em Modelos (separados por vírgula).</summary>
    public string? Modelo { get; set; }
    public string Modelos { get; set; } = "";
    public DateTimeOffset Inicio { get; set; }
    public DateTimeOffset Fim { get; set; }
    public double MinutosAtivos { get; set; }
    public long TokensEntrada { get; set; }
    public long TokensSaida { get; set; }
    public long TokensCacheEscrita { get; set; }
    public long TokensCacheLeitura { get; set; }
    /// <summary>Custo equivalente de API em dólar, calculado no painel pela tabela de preços. Ferramenta sem token informa direto.</summary>
    public decimal CustoUsd { get; set; }
    public int Prompts { get; set; }
    public int PromptsCurtos { get; set; }
    public int PromptsSemContexto { get; set; }
    public int Correcoes { get; set; }
    public int Interrupcoes { get; set; }
    public int UsosDeFerramenta { get; set; }
    public int Subagentes { get; set; }
    public int Skills { get; set; }
    public bool UsouPlano { get; set; }
    public int Compactacoes { get; set; }
    public int NotaPrompt { get; set; }
    public DateTimeOffset RecebidaEm { get; set; }
}
