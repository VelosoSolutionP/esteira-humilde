using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using ProibidoEntrada.Contratos;

namespace ProibidoEntrada.Agente;

sealed record Credencial(Guid AgenteId, string Segredo);

/// <summary>Credencial do agente num arquivo 0600 do volume próprio. Nunca vai para log.</summary>
sealed class Cofrinho(OpcoesAgente o)
{
    string Arquivo => Path.Combine(o.PastaDados, "credencial.json");

    public Credencial? Ler()
    {
        if (!File.Exists(Arquivo))
            return null;
        return JsonSerializer.Deserialize<Credencial>(File.ReadAllText(Arquivo));
    }

    public void Gravar(Credencial c)
    {
        Directory.CreateDirectory(o.PastaDados);
        var tmp = Arquivo + ".tmp";
        using (var f = new FileStream(tmp, new FileStreamOptions
        {
            Mode = FileMode.Create,
            Access = FileAccess.Write,
            UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite,
        }))
        {
            JsonSerializer.Serialize(f, c);
        }
        File.Move(tmp, Arquivo, overwrite: true);
    }
}

public sealed class CredencialRecusadaException(string m) : Exception(m);

/// <summary>Tudo que o agente fala com o painel. Sempre de dentro para fora.</summary>
sealed class ClientePainel(HttpClient http, Cofrinho cofre, OpcoesAgente o, ILogger<ClientePainel> log)
{
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    Credencial? credencial;

    public async Task Entrar(CancellationToken ct)
    {
        credencial = cofre.Ler();
        if (credencial is not null)
            return;
        if (string.IsNullOrEmpty(o.Matricula))
            throw new InvalidOperationException("Primeira execução: defina PE_MATRICULA com o convite gerado no painel.");

        var host = LerHostname() ?? Environment.MachineName;
        var nome = string.IsNullOrEmpty(o.Nome) ? host : o.Nome;
        using var resp = await http.PostAsJsonAsync("api/agente/v1/matricular",
            new PedidoMatricula(o.Matricula, nome, host, OpcoesAgente.Versao), Json, ct);
        if (resp.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.Unauthorized)
            throw new CredencialRecusadaException("O painel recusou o convite (vencido, já usado ou errado). Gere outro no painel.");
        resp.EnsureSuccessStatusCode();
        var r = await resp.Content.ReadFromJsonAsync<RespostaMatricula>(Json, ct)
            ?? throw new InvalidOperationException("Resposta vazia do painel.");
        credencial = new Credencial(r.AgenteId, r.Segredo);
        cofre.Gravar(credencial);
        log.LogInformation("Agente instalado no painel (id {Id}). O convite não serve mais e pode ser apagado do .env.", r.AgenteId);
    }

    public async Task<RespostaBatida> Bater(CancellationToken ct)
    {
        using var req = Pedido(HttpMethod.Post, "api/agente/v1/batida", JsonContent.Create(new Batida(OpcoesAgente.Versao), options: Json));
        using var resp = await http.SendAsync(req, ct);
        Conferir(resp);
        return await resp.Content.ReadFromJsonAsync<RespostaBatida>(Json, ct) ?? new RespostaBatida(false, 30, 360);
    }

    public async Task<JsonElement> Enviar(Inventario inv, CancellationToken ct)
    {
        using var req = Pedido(HttpMethod.Post, "api/agente/v1/inventario", JsonContent.Create(inv, options: Json));
        using var resp = await http.SendAsync(req, ct);
        Conferir(resp);
        return await resp.Content.ReadFromJsonAsync<JsonElement>(Json, ct);
    }

    HttpRequestMessage Pedido(HttpMethod m, string caminho, HttpContent corpo)
    {
        var c = credencial ?? throw new InvalidOperationException("Agente sem credencial.");
        var req = new HttpRequestMessage(m, caminho) { Content = corpo };
        req.Headers.Authorization = new AuthenticationHeaderValue("Agente", $"{c.AgenteId}.{c.Segredo}");
        return req;
    }

    static void Conferir(HttpResponseMessage resp)
    {
        if (resp.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
            throw new CredencialRecusadaException("O painel recusou a credencial do agente (revogado?).");
        resp.EnsureSuccessStatusCode();
    }

    string? LerHostname()
    {
        try
        {
            var f = Path.Combine(o.RaizHost, "etc/hostname");
            return File.Exists(f) ? File.ReadAllText(f).Trim() : null;
        }
        catch (IOException) { return null; }
        catch (UnauthorizedAccessException) { return null; }
    }
}
