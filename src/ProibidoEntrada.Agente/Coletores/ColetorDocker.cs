using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using ProibidoEntrada.Contratos;

namespace ProibidoEntrada.Agente.Coletores;

/// <summary>
/// Containers, pela API do Docker atrás de um proxy que só libera GET em /containers.
/// O agente nunca toca no socket do Docker: quem fala com o socket é root na máquina.
/// Das variáveis de ambiente sai só o NOME das que parecem segredo; o valor fica na máquina.
/// </summary>
public sealed partial class ColetorDocker(HttpClient http)
{
    static readonly string[] OrigensSensiveis =
        ["/", "/etc", "/root", "/proc", "/sys", "/boot", "/dev", "/var/lib/docker", "/var/run/docker.sock", "/run/docker.sock", "/run/containerd"];

    static readonly HashSet<string> NaoSaoSegredo = new(StringComparer.OrdinalIgnoreCase) { "GPG_KEY", "PGP_KEY", "GOSU_GPG_KEY" };

    [GeneratedRegex(@"(?i)(PASS(WORD|WD)?|SENHA|SECRET|TOKEN|API_?KEY|PRIVATE_?KEY|CREDENTIAL|_KEY$|^KEY$|DSN|CONNECTION_?STRING)")]
    private static partial Regex NomeDeSegredo();

    public async Task<List<InfoContainer>> Coletar(List<string> avisos, CancellationToken ct)
    {
        JsonElement lista;
        try
        {
            lista = await http.GetFromJsonAsync<JsonElement>("containers/json?all=1", ct);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            avisos.Add($"Docker não respondeu pelo proxy de leitura ({ex.Message}). Containers ficaram de fora.");
            return [];
        }

        var saida = new List<InfoContainer>();
        foreach (var item in lista.EnumerateArray().Take(2000))
        {
            var id = item.GetProperty("Id").GetString()!;
            JsonElement c;
            try { c = await http.GetFromJsonAsync<JsonElement>($"containers/{id}/json", ct); }
            catch (HttpRequestException) { continue; }
            saida.Add(Ler(c));
        }
        return saida;
    }

    public static InfoContainer Ler(JsonElement c)
    {
        var cfg = c.GetProperty("Config");
        var hc = c.GetProperty("HostConfig");
        var estado = c.GetProperty("State");

        var portas = new List<PortaPublicada>();
        if (c.TryGetProperty("NetworkSettings", out var ns) && ns.TryGetProperty("Ports", out var ps) && ps.ValueKind == JsonValueKind.Object)
        {
            foreach (var p in ps.EnumerateObject())
            {
                if (p.Value.ValueKind != JsonValueKind.Array)
                    continue;
                var (portaCont, proto) = Separar(p.Name);
                foreach (var b in p.Value.EnumerateArray())
                {
                    if (int.TryParse(Texto(b, "HostPort"), out var ph))
                        portas.Add(new PortaPublicada(Texto(b, "HostIp") ?? "", ph, portaCont, proto));
                }
            }
        }

        var montagens = new List<string>();
        if (c.TryGetProperty("Mounts", out var ms) && ms.ValueKind == JsonValueKind.Array)
        {
            foreach (var m in ms.EnumerateArray())
            {
                var origem = (Texto(m, "Source") ?? "").TrimEnd('/');
                if (origem == "") origem = "/";
                if (Texto(m, "Type") == "bind" && OrigensSensiveis.Contains(origem))
                {
                    var rw = m.TryGetProperty("RW", out var r) && r.ValueKind == JsonValueKind.True;
                    montagens.Add($"{origem}:{Texto(m, "Destination")}:{(rw ? "rw" : "ro")}");
                }
            }
        }

        var segredos = new List<string>();
        if (cfg.TryGetProperty("Env", out var env) && env.ValueKind == JsonValueKind.Array)
        {
            foreach (var e in env.EnumerateArray())
            {
                var s = e.GetString() ?? "";
                var i = s.IndexOf('=');
                if (i <= 0)
                    continue;
                var (nome, valor) = (s[..i], s[(i + 1)..]);
                if (valor.Length == 0 || nome.EndsWith("_FILE", StringComparison.OrdinalIgnoreCase) || NaoSaoSegredo.Contains(nome)
                    || valor.StartsWith("/run/secrets/", StringComparison.Ordinal))
                    continue;
                if (NomeDeSegredo().IsMatch(nome))
                    segredos.Add(nome);
            }
        }

        var rotulos = new Dictionary<string, string>();
        if (cfg.TryGetProperty("Labels", out var lb) && lb.ValueKind == JsonValueKind.Object
            && lb.TryGetProperty(Codigos.RotuloPapel, out var papel))
            rotulos[Codigos.RotuloPapel] = papel.GetString() ?? "";

        var saude = estado.TryGetProperty("Health", out var h) && h.ValueKind == JsonValueKind.Object ? Texto(h, "Status") : null;
        var temHealth = cfg.TryGetProperty("Healthcheck", out var hck) && hck.ValueKind == JsonValueKind.Object
            && hck.TryGetProperty("Test", out var t) && t.ValueKind == JsonValueKind.Array
            && t.GetArrayLength() > 0 && t[0].GetString() != "NONE";

        return new InfoContainer
        {
            Nome = (Texto(c, "Name") ?? "").TrimStart('/'),
            Imagem = Texto(cfg, "Image") ?? "",
            Estado = Texto(estado, "Status") ?? "",
            Saude = saude,
            Usuario = Texto(cfg, "User"),
            Privilegiado = hc.TryGetProperty("Privileged", out var pv) && pv.ValueKind == JsonValueKind.True,
            CapacidadesExtras = Lista(hc, "CapAdd"),
            Portas = portas,
            PoliticaReinicio = hc.TryGetProperty("RestartPolicy", out var rp) ? Texto(rp, "Name") : null,
            TemHealthcheck = temHealth,
            LimiteMemoria = hc.TryGetProperty("Memory", out var mem) && mem.TryGetInt64(out var mb) ? mb : 0,
            RaizSomenteLeitura = hc.TryGetProperty("ReadonlyRootfs", out var ro) && ro.ValueKind == JsonValueKind.True,
            SemNovosPrivilegios = Lista(hc, "SecurityOpt").Any(s => s.StartsWith("no-new-privileges", StringComparison.Ordinal)),
            RedeDoHost = Texto(hc, "NetworkMode") == "host",
            PidDoHost = Texto(hc, "PidMode") == "host",
            MontagensSensiveis = montagens,
            VariaveisComCaraDeSegredo = segredos.Distinct().ToList(),
            Reinicios = c.TryGetProperty("RestartCount", out var rc) && rc.TryGetInt32(out var n) ? n : 0,
            Rotulos = rotulos,
        };
    }

    static (int, string) Separar(string chave)
    {
        var p = chave.Split('/');
        return (int.TryParse(p[0], out var n) ? n : 0, p.Length > 1 ? p[1] : "tcp");
    }

    static string? Texto(JsonElement e, string nome) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(nome, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    static List<string> Lista(JsonElement e, string nome) =>
        e.TryGetProperty(nome, out var v) && v.ValueKind == JsonValueKind.Array
            ? v.EnumerateArray().Select(x => x.GetString() ?? "").Where(x => x.Length > 0).ToList()
            : [];
}
