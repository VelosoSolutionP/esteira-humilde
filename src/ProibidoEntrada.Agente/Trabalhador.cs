using ProibidoEntrada.Agente.Coletores;
using ProibidoEntrada.Contratos;

namespace ProibidoEntrada.Agente;

/// <summary>
/// Bate no painel a cada 30 s ("estou vivo, tem pedido?") e descobre a cada 6 h ou quando o painel pede.
/// Erro de rede não derruba o agente: espera e tenta de novo, com intervalo crescente.
/// </summary>
sealed class Trabalhador(
    ClientePainel painel,
    ColetorHost host,
    ColetorDocker? docker,
    ColetorRepos repos,
    ColetorCertificados certificados,
    ColetorGit git,
    ILogger<Trabalhador> log,
    IHostApplicationLifetime vida) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        try
        {
            await painel.Entrar(ct);
        }
        catch (Exception ex) when (ex is CredencialRecusadaException or InvalidOperationException)
        {
            log.LogCritical("{Motivo}", ex.Message);
            Environment.ExitCode = 2;
            vida.StopApplication();
            return;
        }

        var proxima = DateTimeOffset.MinValue;
        var espera = TimeSpan.FromSeconds(30);
        var falhas = 0;
        while (!ct.IsCancellationRequested)
        {
            try
            {
                var b = await painel.Bater(ct);
                espera = TimeSpan.FromSeconds(Math.Clamp(b.IntervaloBatidaSegundos, 10, 600));
                if (b.DescobrirAgora || DateTimeOffset.UtcNow >= proxima)
                {
                    await Descobrir(ct);
                    proxima = DateTimeOffset.UtcNow.AddMinutes(Math.Clamp(b.IntervaloDescobertaMinutos, 15, 1440));
                }
                falhas = 0;
                // Sinal de vida para o healthcheck do container: atualizado a cada batida que deu certo.
                await File.WriteAllTextAsync(Path.Combine(Path.GetTempPath(), "vivo"), DateTimeOffset.UtcNow.ToString("O"), ct);
            }
            catch (CredencialRecusadaException ex)
            {
                log.LogError("{Motivo} Tento de novo em 5 minutos.", ex.Message);
                espera = TimeSpan.FromMinutes(5);
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested)
            {
                falhas++;
                espera = TimeSpan.FromSeconds(Math.Min(600, 15 * Math.Pow(2, Math.Min(falhas, 6))));
                log.LogWarning("Painel fora de alcance ({Erro}). Nova tentativa em {S} s.", ex.Message, (int)espera.TotalSeconds);
            }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                // Erro inesperado numa descoberta não derruba o agente: registra e tenta na próxima janela.
                log.LogError(ex, "Descoberta falhou; nova tentativa em 15 minutos.");
                proxima = DateTimeOffset.UtcNow.AddMinutes(15);
            }
            await Task.Delay(espera, ct);
        }
    }

    async Task Descobrir(CancellationToken ct)
    {
        var inicio = DateTimeOffset.UtcNow;
        log.LogInformation("Descoberta começou.");
        var avisos = new List<string>();
        var inv = new Inventario
        {
            ColetadoEm = inicio,
            VersaoAgente = OpcoesAgente.Versao,
            Host = host.Coletar(avisos),
            Containers = docker is null ? [] : await docker.Coletar(avisos, ct),
            Repositorios = await repos.Coletar(avisos, ct),
            Certificados = await certificados.Coletar(ct),
            ContasGit = await git.Coletar(ct),
            Avisos = avisos,
        };
        inv = inv with { Host = inv.Host! with { DockerEncontrado = inv.Containers.Count > 0 } };
        var r = await painel.Enviar(inv, ct);
        log.LogInformation("Descoberta enviada em {S:0.0} s: {Resultado}", (DateTimeOffset.UtcNow - inicio).TotalSeconds, r.GetRawText());
    }
}
