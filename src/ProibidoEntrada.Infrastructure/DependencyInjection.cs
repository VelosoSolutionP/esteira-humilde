using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using ProibidoEntrada.Application;
using ProibidoEntrada.Infrastructure.Persistencia;
using ProibidoEntrada.Infrastructure.Seguranca;
using ProibidoEntrada.Varredura;
using StackExchange.Redis;

namespace ProibidoEntrada.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AdicionarInfra(this IServiceCollection s, IConfiguration cfg)
    {
        var conexao = cfg.GetConnectionString("Postgres")
            ?? throw new InvalidOperationException("Falta ConnectionStrings:Postgres.");
        s.AddDbContext<AppDb>(o => o.UseNpgsql(conexao, n =>
            n.MigrationsHistoryTable("__ef_migrations", AppDb.Schema)));
        s.AddScoped<IAppDb>(sp => sp.GetRequiredService<AppDb>());

        var redis = cfg.GetConnectionString("Redis")
            ?? throw new InvalidOperationException("Falta ConnectionStrings:Redis.");
        s.AddSingleton<IConnectionMultiplexer>(_ => ConnectionMultiplexer.Connect(redis));
        s.AddSingleton<ITrava, TravaRedis>();

        s.AddSingleton(TimeProvider.System);
        s.AddSingleton(cfg.GetSection("Jwt").Get<OpcoesJwt>() ?? new OpcoesJwt());
        s.AddSingleton(cfg.GetSection("Varredura").Get<OpcoesVarredura>() ?? new OpcoesVarredura());
        s.AddHttpClient<ConsultaOsv>(c =>
        {
            c.BaseAddress = new Uri("https://api.osv.dev/");
            c.Timeout = TimeSpan.FromSeconds(60);
            c.DefaultRequestHeaders.UserAgent.ParseAdd("proibido-entrada/0.1");
        });
        s.AddScoped<IScannerSeguranca, ScannerDeterministico>();

        s.AddScoped<ServicoAuth>();
        s.AddScoped<CicloQa>();
        s.AddScoped<ServicoVerificacao>();
        s.AddScoped<ServicoAgentes>();
        s.AddSingleton(cfg.GetSection("Entregas").Get<OpcoesEntregas>() ?? new OpcoesEntregas());
        s.AddSingleton(cfg.GetSection("Avisos").Get<OpcoesAvisos>() ?? new OpcoesAvisos());
        s.AddHttpClient<IAvisos, Avisos>();
        s.AddScoped<ServicoEntregas>();
        s.AddScoped<ServicoSeguranca>();
        s.AddSingleton(cfg.GetSection("Ia").Get<OpcoesIa>() ?? new OpcoesIa());
        s.AddScoped<ServicoIa>();
        return s;
    }
}

/// <summary>Trava no Redis (SET NX com validade); solta só se ainda for dona da chave.</summary>
public sealed class TravaRedis(IConnectionMultiplexer redis) : ITrava
{
    const string Soltar = "if redis.call('get', KEYS[1]) == ARGV[1] then return redis.call('del', KEYS[1]) else return 0 end";

    public async Task<IAsyncDisposable?> TentarAsync(string chave, TimeSpan validade)
    {
        var db = redis.GetDatabase();
        var dono = Guid.NewGuid().ToString("N");
        var k = "pe:trava:" + chave;
        if (!await db.StringSetAsync(k, dono, validade, When.NotExists))
            return null;
        return new Liberar(async () => await db.ScriptEvaluateAsync(Soltar, [k], [dono]));
    }

    sealed class Liberar(Func<Task> acao) : IAsyncDisposable
    {
        public async ValueTask DisposeAsync() => await acao();
    }
}
