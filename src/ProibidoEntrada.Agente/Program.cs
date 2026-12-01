using ProibidoEntrada.Agente;
using ProibidoEntrada.Agente.Coletores;
using ProibidoEntrada.Varredura;

var builder = Host.CreateApplicationBuilder(args);
var o = OpcoesAgente.DoAmbiente(Environment.GetEnvironmentVariable);
var s = builder.Services;
s.AddSingleton(o);
s.AddSingleton(new OpcoesVarredura
{
    RaizPermitida = o.Repos ?? "/repos",
    ConsultarDependencias = o.ConsultarDependencias,
    ProibirSqlite = o.ProibirSqlite,
});
s.AddHttpClient<ConsultaOsv>(c =>
{
    c.BaseAddress = new Uri("https://api.osv.dev/");
    c.Timeout = TimeSpan.FromSeconds(60);
    c.DefaultRequestHeaders.UserAgent.ParseAdd("proibido-entrada-agente/" + OpcoesAgente.Versao);
});
s.AddSingleton<ScannerDeterministico>();
s.AddSingleton<Cofrinho>();
s.AddHttpClient<ClientePainel>(c =>
{
    c.BaseAddress = o.Painel;
    c.Timeout = TimeSpan.FromMinutes(2);
    c.DefaultRequestHeaders.UserAgent.ParseAdd("proibido-entrada-agente/" + OpcoesAgente.Versao);
});
s.AddHttpClient("github", c => { c.Timeout = TimeSpan.FromSeconds(30); c.DefaultRequestHeaders.UserAgent.ParseAdd("proibido-entrada-agente"); });
s.AddHttpClient("gitlab", c => { c.Timeout = TimeSpan.FromSeconds(30); c.DefaultRequestHeaders.UserAgent.ParseAdd("proibido-entrada-agente"); });
s.AddHttpClient("azure", c => { c.Timeout = TimeSpan.FromSeconds(30); c.DefaultRequestHeaders.UserAgent.ParseAdd("proibido-entrada-agente"); });
s.AddSingleton<ColetorHost>();
s.AddSingleton<ColetorRepos>();
s.AddSingleton<ColetorCertificados>();
s.AddSingleton<ColetorGit>();
if (o.Docker is { } docker)
    s.AddHttpClient<ColetorDocker>(c => { c.BaseAddress = docker; c.Timeout = TimeSpan.FromSeconds(20); });
s.AddHostedService(sp => new Trabalhador(
    sp.GetRequiredService<ClientePainel>(),
    sp.GetRequiredService<ColetorHost>(),
    o.Docker is null ? null : sp.GetRequiredService<ColetorDocker>(),
    sp.GetRequiredService<ColetorRepos>(),
    sp.GetRequiredService<ColetorCertificados>(),
    sp.GetRequiredService<ColetorGit>(),
    sp.GetRequiredService<ILogger<Trabalhador>>(),
    sp.GetRequiredService<IHostApplicationLifetime>()));

await builder.Build().RunAsync();
