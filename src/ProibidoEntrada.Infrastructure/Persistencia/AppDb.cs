using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using ProibidoEntrada.Application;
using ProibidoEntrada.Domain;

namespace ProibidoEntrada.Infrastructure.Persistencia;

/// <summary>
/// Banco do proibido-ENTRADA. Fica no Postgres do ecossistema ZEST, em schema próprio,
/// e separa os dados por empresa (CNPJ). Toda gravação gera linha de auditoria encadeada por hash.
/// </summary>
public sealed class AppDb(DbContextOptions<AppDb> options, IUsuarioAtual usuario, TimeProvider relogio)
    : DbContext(options), IAppDb
{
    public const string Schema = "proibido_entrada";

    public DbSet<Empresa> Empresas => Set<Empresa>();
    public DbSet<Usuario> Usuarios => Set<Usuario>();
    public DbSet<Projeto> Projetos => Set<Projeto>();
    public DbSet<Verificacao> Verificacoes => Set<Verificacao>();
    public DbSet<Achado> Achados => Set<Achado>();
    public DbSet<Excecao> Excecoes => Set<Excecao>();
    public DbSet<Historia> Historias => Set<Historia>();
    public DbSet<CasoTeste> Casos => Set<CasoTeste>();
    public DbSet<Execucao> Execucoes => Set<Execucao>();
    public DbSet<Defeito> Defeitos => Set<Defeito>();
    public DbSet<RegistroAuditoria> Auditoria => Set<RegistroAuditoria>();
    public DbSet<Agente> Agentes => Set<Agente>();
    public DbSet<Matricula> Matriculas => Set<Matricula>();
    public DbSet<Descoberta> Descobertas => Set<Descoberta>();
    public DbSet<Risco> Riscos => Set<Risco>();
    public DbSet<EventoEntrega> EventosEntrega => Set<EventoEntrega>();
    public DbSet<ChaveIa> ChavesIa => Set<ChaveIa>();
    public DbSet<SessaoIa> SessoesIa => Set<SessaoIa>();

    /// <summary>Lido a cada consulta pelo filtro global: cada empresa só enxerga o que é dela.</summary>
    public string? TenantAtual => usuario.Cnpj;

    protected override void OnModelCreating(ModelBuilder b)
    {
        b.HasDefaultSchema(Schema);

        b.Entity<Empresa>(e =>
        {
            e.HasKey(x => x.Cnpj);
            e.Property(x => x.Cnpj).HasMaxLength(14);
            e.Property(x => x.Nome).HasMaxLength(200);
        });
        b.Entity<Usuario>(e =>
        {
            e.HasIndex(x => new { x.TenantCnpj, x.Email }).IsUnique();
            e.Property(x => x.Email).HasMaxLength(200);
            e.Property(x => x.Nome).HasMaxLength(200);
            e.Property(x => x.Papel).HasConversion<string>().HasMaxLength(20);
        });
        b.Entity<Projeto>(e =>
        {
            e.HasIndex(x => new { x.TenantCnpj, x.Nome }).IsUnique();
            e.Property(x => x.Nome).HasMaxLength(120);
            e.Property(x => x.ModoPortao).HasConversion<string>().HasMaxLength(20);
        });
        b.Entity<Verificacao>(e =>
        {
            e.HasIndex(x => new { x.TenantCnpj, x.ProjetoId, x.IniciadaEm });
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.ModoNaHora).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.Portao).HasConversion<string>().HasMaxLength(20);
            e.HasMany(x => x.Achados).WithOne().HasForeignKey(x => x.VerificacaoId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<Projeto>().WithMany().HasForeignKey(x => x.ProjetoId).OnDelete(DeleteBehavior.Restrict);
        });
        b.Entity<Achado>(e =>
        {
            e.HasIndex(x => x.ImpressaoDigital);
            e.Property(x => x.Regra).HasConversion<string>().HasMaxLength(30);
            e.Property(x => x.Severidade).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.ImpressaoDigital).HasMaxLength(64);
        });
        b.Entity<Excecao>(e =>
        {
            e.HasIndex(x => new { x.TenantCnpj, x.ProjetoId, x.ImpressaoDigital });
            e.HasOne<Projeto>().WithMany().HasForeignKey(x => x.ProjetoId).OnDelete(DeleteBehavior.Restrict);
        });
        b.Entity<Historia>(e =>
        {
            e.HasIndex(x => new { x.TenantCnpj, x.ProjetoId, x.Codigo }).IsUnique();
            e.HasMany(x => x.Casos).WithOne().HasForeignKey(x => x.HistoriaId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<Projeto>().WithMany().HasForeignKey(x => x.ProjetoId).OnDelete(DeleteBehavior.Restrict);
        });
        b.Entity<CasoTeste>(e =>
        {
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
            e.HasMany(x => x.Execucoes).WithOne().HasForeignKey(x => x.CasoId).OnDelete(DeleteBehavior.Cascade);
        });
        b.Entity<Execucao>(e =>
        {
            e.Property(x => x.Tipo).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.Resultado).HasConversion<string>().HasMaxLength(20);
        });
        b.Entity<Defeito>(e =>
        {
            e.HasIndex(x => new { x.TenantCnpj, x.Status });
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.Severidade).HasConversion<string>().HasMaxLength(20);
            e.HasOne<Historia>().WithMany().HasForeignKey(x => x.HistoriaId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<CasoTeste>().WithMany().HasForeignKey(x => x.CasoId).OnDelete(DeleteBehavior.SetNull);
        });
        b.Entity<Agente>(e =>
        {
            e.HasIndex(x => new { x.TenantCnpj, x.Nome });
            e.Property(x => x.Nome).HasMaxLength(120);
            e.Property(x => x.Host).HasMaxLength(200);
            e.Property(x => x.Versao).HasMaxLength(40);
            e.Property(x => x.SegredoHash).HasMaxLength(64);
        });
        b.Entity<Matricula>(e =>
        {
            e.HasIndex(x => x.TokenHash).IsUnique();
            e.Property(x => x.TokenHash).HasMaxLength(64);
            e.Property(x => x.Nome).HasMaxLength(120);
        });
        b.Entity<Descoberta>(e =>
        {
            e.HasIndex(x => new { x.TenantCnpj, x.AgenteId, x.RecebidaEm });
            e.Property(x => x.Inventario).HasColumnType("text");
            e.Property(x => x.Avisos).HasColumnType("text");
            e.Property(x => x.HashInventario).HasMaxLength(64);
            e.HasOne<Agente>().WithMany().HasForeignKey(x => x.AgenteId).OnDelete(DeleteBehavior.Restrict);
            e.HasMany(x => x.Riscos).WithOne().HasForeignKey(x => x.DescobertaId).OnDelete(DeleteBehavior.Cascade);
        });
        b.Entity<Risco>(e =>
        {
            e.HasIndex(x => new { x.TenantCnpj, x.DescobertaId });
            e.Property(x => x.Codigo).HasMaxLength(40);
            e.Property(x => x.Categoria).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.Severidade).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.Ativo).HasMaxLength(300);
            e.Property(x => x.ImpressaoDigital).HasMaxLength(64);
        });
        b.Entity<ChaveIa>(e =>
        {
            e.HasIndex(x => new { x.TenantCnpj, x.Dev });
            e.Property(x => x.Dev).HasMaxLength(80);
            e.Property(x => x.SegredoHash).HasMaxLength(64);
        });
        b.Entity<SessaoIa>(e =>
        {
            e.HasOne<ChaveIa>().WithMany().HasForeignKey(x => x.ChaveId).OnDelete(DeleteBehavior.Restrict);
            e.HasIndex(x => new { x.TenantCnpj, x.ChaveId, x.Ferramenta, x.SessaoId }).IsUnique();
            e.HasIndex(x => new { x.TenantCnpj, x.Fim });
            e.HasIndex(x => new { x.TenantCnpj, x.Repositorio, x.Tarefa });
            e.Property(x => x.Ferramenta).HasMaxLength(20);
            e.Property(x => x.SessaoId).HasMaxLength(100);
            e.Property(x => x.Dev).HasMaxLength(80);
            e.Property(x => x.Repositorio).HasMaxLength(200);
            e.Property(x => x.Branch).HasMaxLength(200);
            e.Property(x => x.Tarefa).HasMaxLength(80);
            e.Property(x => x.Modelo).HasMaxLength(100);
            e.Property(x => x.Modelos).HasMaxLength(1000);
            e.Property(x => x.CustoUsd).HasPrecision(12, 4);
        });
        b.Entity<EventoEntrega>(e =>
        {
            e.HasIndex(x => new { x.TenantCnpj, x.Repositorio, x.Hash }).IsUnique();
            e.HasIndex(x => new { x.TenantCnpj, x.Repositorio, x.Tarefa });
            e.HasIndex(x => new { x.TenantCnpj, x.Quando });
            e.Property(x => x.Repositorio).HasMaxLength(200);
            e.Property(x => x.Hash).HasMaxLength(64);
            e.Property(x => x.Ambiente).HasMaxLength(60);
            e.Property(x => x.Commit).HasMaxLength(64);
            e.Property(x => x.Titulo).HasMaxLength(300);
            e.Property(x => x.Autor).HasMaxLength(100);
            e.Property(x => x.Quem).HasMaxLength(100);
            e.Property(x => x.Origem).HasMaxLength(200);
            e.Property(x => x.Tarefa).HasMaxLength(60);
            e.Property(x => x.Dev).HasMaxLength(100);
            e.Property(x => x.Tipo).HasMaxLength(20);
            e.Property(x => x.Chegaram).HasMaxLength(4000);
        });
        b.Entity<RegistroAuditoria>(e =>
        {
            e.ToTable("auditoria");
            e.HasIndex(x => new { x.TenantCnpj, x.Id });
            // text, e não jsonb: o jsonb reescreve o JSON e quebraria o hash.
            e.Property(x => x.Dados).HasColumnType("text");
            e.Property(x => x.Hash).HasMaxLength(64);
            e.Property(x => x.HashAnterior).HasMaxLength(64);
        });

        foreach (var tipo in b.Model.GetEntityTypes())
        {
            // Ids nascem no código (Guid v7): nunca gerados pelo banco.
            if (tipo.FindPrimaryKey()?.Properties is [{ ClrType: var tk } chave] && tk == typeof(Guid))
                chave.ValueGenerated = Microsoft.EntityFrameworkCore.Metadata.ValueGenerated.Never;
            if (typeof(IDoTenant).IsAssignableFrom(tipo.ClrType))
            {
                tipo.FindProperty(nameof(IDoTenant.TenantCnpj))!.SetMaxLength(14);
                var metodo = typeof(AppDb).GetMethod(nameof(FiltrarTenant),
                    System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
                metodo.MakeGenericMethod(tipo.ClrType).Invoke(this, [b]);
            }
        }

        NomesEmSnakeCase(b);
    }

    void FiltrarTenant<T>(ModelBuilder b) where T : class, IDoTenant =>
        b.Entity<T>().HasQueryFilter(x => x.TenantCnpj == TenantAtual);

    static void NomesEmSnakeCase(ModelBuilder b)
    {
        foreach (var t in b.Model.GetEntityTypes())
        {
            if (t.GetTableName() is { } tabela && t.ClrType != typeof(RegistroAuditoria))
                t.SetTableName(Snake(tabela));
            foreach (var p in t.GetProperties())
                p.SetColumnName(Snake(p.Name));
            foreach (var k in t.GetKeys())
                k.SetName(Snake(k.GetName()!));
            foreach (var fk in t.GetForeignKeys())
                fk.SetConstraintName(Snake(fk.GetConstraintName()!));
            foreach (var i in t.GetIndexes())
                i.SetDatabaseName(Snake(i.GetDatabaseName()!));
        }
    }

    static string Snake(string nome)
    {
        var sb = new StringBuilder(nome.Length + 8);
        for (var i = 0; i < nome.Length; i++)
        {
            var c = nome[i];
            if (char.IsUpper(c))
            {
                if (i > 0 && nome[i - 1] != '_' && !char.IsUpper(nome[i - 1]))
                    sb.Append('_');
                sb.Append(char.ToLowerInvariant(c));
            }
            else
            {
                sb.Append(c);
            }
        }
        return sb.ToString();
    }

    /// <summary>Todo caminho de gravação passa pela mesma regra (tenant + auditoria).</summary>
    public override int SaveChanges(bool acceptAllChangesOnSuccess) =>
        SaveChangesAsync(acceptAllChangesOnSuccess).GetAwaiter().GetResult();

    public override Task<int> SaveChangesAsync(CancellationToken ct = default) => SaveChangesAsync(true, ct);

    public override async Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken ct = default)
    {
        CarimbarTenant();
        var mudancas = ColetarMudancas();
        if (mudancas.Count == 0)
            return await base.SaveChangesAsync(acceptAllChangesOnSuccess, ct);

        var relacional = Database.IsRelational();
        var transacaoPropria = relacional && Database.CurrentTransaction is null
            ? await Database.BeginTransactionAsync(ct)
            : null;
        try
        {
            foreach (var grupo in mudancas.GroupBy(m => m.Tenant))
            {
                if (relacional)
                {
                    // Um gravador por empresa por vez: a cadeia de hash não se ramifica.
                    await Database.ExecuteSqlInterpolatedAsync(
                        $"SELECT pg_advisory_xact_lock(hashtext({"auditoria:" + grupo.Key}))", ct);
                }
                var anterior = await Auditoria.IgnoreQueryFilters()
                    .Where(a => a.TenantCnpj == grupo.Key)
                    .OrderByDescending(a => a.Id)
                    .Select(a => a.Hash)
                    .FirstOrDefaultAsync(ct) ?? "";
                foreach (var m in grupo)
                {
                    var reg = new RegistroAuditoria
                    {
                        TenantCnpj = m.Tenant,
                        UsuarioId = usuario.Id,
                        Acao = m.Acao,
                        Entidade = m.Entidade,
                        EntidadeId = m.EntidadeId,
                        Dados = m.Dados,
                        Em = Microssegundos(relogio.GetUtcNow()),
                        HashAnterior = anterior,
                    };
                    reg.Hash = HashDoRegistro(reg);
                    anterior = reg.Hash;
                    Auditoria.Add(reg);
                }
            }

            var n = await base.SaveChangesAsync(acceptAllChangesOnSuccess, ct);
            if (transacaoPropria is not null)
                await transacaoPropria.CommitAsync(ct);
            return n;
        }
        finally
        {
            if (transacaoPropria is not null)
                await transacaoPropria.DisposeAsync();
        }
    }

    /// <summary>O Postgres guarda microssegundos; o hash usa a mesma precisão para conferir depois.</summary>
    static DateTimeOffset Microssegundos(DateTimeOffset t) => new(t.UtcTicks - t.UtcTicks % 10, TimeSpan.Zero);

    public static string HashDoRegistro(RegistroAuditoria r)
    {
        var texto = string.Join('|', r.HashAnterior, r.TenantCnpj, r.UsuarioId?.ToString() ?? "", r.Acao,
            r.Entidade, r.EntidadeId, r.Dados, r.Em.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ss.ffffffZ"));
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(texto)));
    }

    void CarimbarTenant()
    {
        foreach (var e in ChangeTracker.Entries<IDoTenant>())
        {
            if (e.State == EntityState.Added && string.IsNullOrEmpty(e.Entity.TenantCnpj))
                e.Entity.TenantCnpj = TenantAtual
                    ?? throw new InvalidOperationException("Gravação sem empresa identificada.");
            else if (e.State != EntityState.Unchanged && TenantAtual is { } t && e.Entity.TenantCnpj != t)
                throw new SemPermissaoException("Gravação em dado de outra empresa.");
        }
    }

    sealed record Mudanca(string Tenant, string Acao, string Entidade, string EntidadeId, string Dados);

    static readonly HashSet<string> CamposMascarados = [nameof(Usuario.SenhaHash), nameof(Agente.SegredoHash), nameof(Matricula.TokenHash), nameof(ChaveIa.SegredoHash)];

    /// <summary>
    /// Risco é derivado: sai do inventário pelas regras do catálogo. O inventário entra na auditoria pelo hash,
    /// e com ele dá para refazer o diagnóstico. Auditar cada risco só encheria a tabela.
    /// </summary>
    static readonly HashSet<Type> NaoAuditados = [typeof(Risco), typeof(EventoEntrega), typeof(SessaoIa)];

    List<Mudanca> ColetarMudancas()
    {
        var lista = new List<Mudanca>();
        foreach (var e in ChangeTracker.Entries())
        {
            if (e.Entity is RegistroAuditoria || NaoAuditados.Contains(e.Entity.GetType())
                || e.State is EntityState.Unchanged or EntityState.Detached)
                continue;
            var tenant = e.Entity switch
            {
                IDoTenant t => t.TenantCnpj,
                Empresa emp => emp.Cnpj,
                _ => null,
            };
            if (string.IsNullOrEmpty(tenant))
                continue;

            var dados = new Dictionary<string, object?>();
            foreach (var p in e.Properties)
            {
                if (e.State == EntityState.Modified && !p.IsModified)
                    continue;
                var nome = p.Metadata.Name;
                object? Valor(object? v) => CamposMascarados.Contains(nome) ? "***"
                    : nome == nameof(Descoberta.Inventario) && v is string inv ? $"({inv.Length} caracteres; ver HashInventario)"
                    : v;
                dados[nome] = e.State switch
                {
                    EntityState.Added => Valor(p.CurrentValue),
                    EntityState.Deleted => Valor(p.OriginalValue),
                    _ => new[] { Valor(p.OriginalValue), Valor(p.CurrentValue) },
                };
            }
            var id = e.Metadata.FindPrimaryKey()!.Properties.Select(k => e.Property(k.Name).CurrentValue?.ToString());
            lista.Add(new Mudanca(
                tenant,
                e.State switch { EntityState.Added => "criou", EntityState.Deleted => "apagou", _ => "alterou" },
                e.Metadata.ClrType.Name,
                string.Join(",", id),
                JsonSerializer.Serialize(dados, JsonOpcoes)));
        }
        return lista;
    }

    static readonly JsonSerializerOptions JsonOpcoes = new()
    {
        Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() },
    };
}
