using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using ProibidoEntrada.Application;
using ProibidoEntrada.Domain;
using ProibidoEntrada.Infrastructure.Persistencia;
using ProibidoEntrada.Infrastructure.Seguranca;

namespace ProibidoEntrada.Api;

public sealed class UsuarioAtualHttp(IHttpContextAccessor http) : IUsuarioAtual
{
    System.Security.Claims.ClaimsPrincipal? U => http.HttpContext?.User;

    public string? Cnpj => U?.FindFirst(Claims.Tenant)?.Value;

    public Guid? Id => Guid.TryParse(U?.FindFirst("sub")?.Value, out var g) ? g : null;

    public Papel? Papel => Enum.TryParse<Papel>(U?.FindFirst(Claims.Papel)?.Value, out var p) ? p : null;
}

/// <summary>Usuário fixo para os comandos de linha (sem requisição HTTP).</summary>
public sealed class UsuarioDoComando(string cnpj) : IUsuarioAtual
{
    public string? Cnpj => cnpj;
    public Guid? Id => null;
    public Papel? Papel => Domain.Papel.Dono;
}

public sealed class TratadorDeErros(IProblemDetailsService problemas, ILogger<TratadorDeErros> log) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext ctx, Exception ex, CancellationToken ct)
    {
        var (status, titulo) = ex switch
        {
            RegraVioladaException => (StatusCodes.Status409Conflict, ex.Message),
            Varredura.CaminhoInvalidoException => (StatusCodes.Status409Conflict, ex.Message),
            NaoEncontradoException => (StatusCodes.Status404NotFound, ex.Message),
            SemPermissaoException => (StatusCodes.Status403Forbidden, ex.Message),
            LoginInvalidoException => (StatusCodes.Status401Unauthorized, ex.Message),
            MuitasTentativasException => (StatusCodes.Status429TooManyRequests, ex.Message),
            BadHttpRequestException => (StatusCodes.Status400BadRequest, "Pedido inválido."),
            DbUpdateException when ex.InnerException?.Message.Contains("23505") == true
                || ex.InnerException?.Message.Contains("duplicate key") == true
                => (StatusCodes.Status409Conflict, "Já existe um registro com esses dados."),
            _ => (StatusCodes.Status500InternalServerError, "Erro inesperado. O registro técnico ficou no log."),
        };
        if (status == 500)
            log.LogError(ex, "Erro não tratado em {Caminho}", ctx.Request.Path);

        ctx.Response.StatusCode = status;
        return await problemas.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = ctx,
            ProblemDetails = new ProblemDetails { Status = status, Title = titulo },
            Exception = ex,
        });
    }
}

public static class Comandos
{
    public static async Task<int> Executar(IServiceProvider sp, string[] args)
    {
        if (args[0] == "migrar")
        {
            using var e = sp.CreateScope();
            await e.ServiceProvider.GetRequiredService<AppDb>().Database.MigrateAsync();
            Console.WriteLine("Migrations aplicadas.");
            return 0;
        }

        // dono <cnpj> <email> "<nome>" "<nome da empresa>"   (senha em PE_SENHA_DONO)
        if (args.Length < 5)
        {
            Console.Error.WriteLine("Uso: dono <cnpj> <email> \"<nome>\" \"<empresa>\"  (senha na variável PE_SENHA_DONO)");
            return 2;
        }
        var cnpj = ServicoAuth.SoDigitos(args[1]);
        var senha = Environment.GetEnvironmentVariable("PE_SENHA_DONO");
        if (cnpj.Length != 14 || string.IsNullOrEmpty(senha))
        {
            Console.Error.WriteLine("CNPJ precisa de 14 dígitos e a senha vem de PE_SENHA_DONO.");
            return 2;
        }
        ServicoAuth.ValidarSenhaNova(senha);

        using var escopo = sp.CreateScope();
        var opcoes = escopo.ServiceProvider.GetRequiredService<DbContextOptions<AppDb>>();
        await using var db = new AppDb(opcoes, new UsuarioDoComando(cnpj), TimeProvider.System);
        await db.Database.MigrateAsync();

        if (!await db.Empresas.AnyAsync(x => x.Cnpj == cnpj))
            db.Empresas.Add(new Empresa { Cnpj = cnpj, Nome = args[4], CriadoEm = DateTimeOffset.UtcNow });
        var email = args[2].Trim().ToLowerInvariant();
        if (await db.Usuarios.AnyAsync(u => u.Email == email))
        {
            Console.Error.WriteLine("Esse e-mail já existe nessa empresa.");
            return 1;
        }
        db.Usuarios.Add(new Usuario
        {
            Nome = args[3],
            Email = email,
            SenhaHash = ServicoAuth.HashSenha(senha),
            Papel = Papel.Dono,
            CriadoEm = DateTimeOffset.UtcNow,
        });
        await db.SaveChangesAsync();
        Console.WriteLine($"Dono criado na empresa {cnpj}.");
        return 0;
    }
}
