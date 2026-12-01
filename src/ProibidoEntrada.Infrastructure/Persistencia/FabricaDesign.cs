using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using ProibidoEntrada.Application;
using ProibidoEntrada.Domain;

namespace ProibidoEntrada.Infrastructure.Persistencia;

/// <summary>Só para o "dotnet ef" gerar migrations sem subir a API.</summary>
public sealed class FabricaDesign : IDesignTimeDbContextFactory<AppDb>
{
    public AppDb CreateDbContext(string[] args)
    {
        var conexao = Environment.GetEnvironmentVariable("ConnectionStrings__Postgres")
            ?? "Host=127.0.0.1;Port=5434;Database=zest;Username=proibido_entrada";
        var o = new DbContextOptionsBuilder<AppDb>()
            .UseNpgsql(conexao, n => n.MigrationsHistoryTable("__ef_migrations", AppDb.Schema))
            .Options;
        return new AppDb(o, new SemUsuario(), TimeProvider.System);
    }

    sealed class SemUsuario : IUsuarioAtual
    {
        public string? Cnpj => null;
        public Guid? Id => null;
        public Papel? Papel => null;
    }
}
