using Microsoft.EntityFrameworkCore;
using ProibidoEntrada.Domain;

namespace ProibidoEntrada.Application;

public interface IAppDb
{
    DbSet<Empresa> Empresas { get; }
    DbSet<Usuario> Usuarios { get; }
    DbSet<Projeto> Projetos { get; }
    DbSet<Verificacao> Verificacoes { get; }
    DbSet<Achado> Achados { get; }
    DbSet<Excecao> Excecoes { get; }
    DbSet<Historia> Historias { get; }
    DbSet<CasoTeste> Casos { get; }
    DbSet<Execucao> Execucoes { get; }
    DbSet<Defeito> Defeitos { get; }
    DbSet<RegistroAuditoria> Auditoria { get; }
    DbSet<Agente> Agentes { get; }
    DbSet<Matricula> Matriculas { get; }
    DbSet<Descoberta> Descobertas { get; }
    DbSet<Risco> Riscos { get; }
    DbSet<EventoEntrega> EventosEntrega { get; }
    DbSet<ChaveIa> ChavesIa { get; }
    DbSet<SessaoIa> SessoesIa { get; }
    Task<int> SaveChangesAsync(CancellationToken ct = default);
}

/// <summary>Quem está pedindo: a empresa (CNPJ) e a pessoa, vindos do token.</summary>
public interface IUsuarioAtual
{
    string? Cnpj { get; }
    Guid? Id { get; }
    Papel? Papel { get; }
}

public class RegraVioladaException(string mensagem) : Exception(mensagem);

public class NaoEncontradoException(string mensagem) : Exception(mensagem);

public class SemPermissaoException(string mensagem) : Exception(mensagem);
