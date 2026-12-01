using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using ProibidoEntrada.Domain;

namespace ProibidoEntrada.Varredura;

/// <summary>
/// Dependências com vulnerabilidade conhecida, pela base pública OSV (osv.dev).
/// Lê package-lock.json (npm), Directory.Packages.props/.csproj (NuGet) e requirements.txt (PyPI).
/// Sai daqui só nome e versão de pacote: nenhum código e nenhum dado da empresa.
/// </summary>
public sealed partial class ConsultaOsv(HttpClient http)
{
    const int MaxDetalhes = 300;

    sealed record Pacote(string Ecossistema, string Nome, string Versao, string Arquivo, bool SoDesenvolvimento);

    public async Task<List<AchadoBruto>> VerificarAsync(string raiz, IReadOnlyList<string> arquivos, CancellationToken ct)
    {
        var pacotes = new List<Pacote>();
        foreach (var rel in arquivos)
        {
            var nome = Path.GetFileName(rel);
            var abs = Path.Combine(raiz, rel);
            try
            {
                if (nome == "package-lock.json")
                    pacotes.AddRange(LerNpm(abs, rel));
                else if (nome == "Directory.Packages.props" || nome.EndsWith(".csproj", StringComparison.Ordinal))
                    pacotes.AddRange(LerNuget(abs, rel));
                else if (nome == "requirements.txt")
                    pacotes.AddRange(LerPip(abs, rel));
            }
            catch (Exception ex) when (ex is JsonException or System.Xml.XmlException or IOException)
            {
                // Arquivo de dependência ilegível: segue com os outros.
            }
        }

        var unicos = pacotes
            .GroupBy(p => (p.Ecossistema, p.Nome, p.Versao, p.Arquivo))
            .Select(g => g.First() with { SoDesenvolvimento = g.All(x => x.SoDesenvolvimento) })
            .ToList();
        if (unicos.Count == 0)
            return [];

        var vulnsPorPacote = new Dictionary<Pacote, List<string>>();
        foreach (var lote in unicos.Chunk(500))
        {
            var corpo = new
            {
                queries = lote.Select(p => new { package = new { name = p.Nome, ecosystem = p.Ecossistema }, version = p.Versao }),
            };
            using var resp = await http.PostAsJsonAsync("v1/querybatch", corpo, ct);
            resp.EnsureSuccessStatusCode();
            var r = await resp.Content.ReadFromJsonAsync<RespostaLote>(ct);
            for (var i = 0; i < lote.Length && r?.Results is { } res && i < res.Count; i++)
            {
                var ids = res[i].Vulns?.Select(v => v.Id).ToList();
                if (ids is { Count: > 0 })
                    vulnsPorPacote[lote[i]] = ids;
            }
        }

        var detalhes = new Dictionary<string, DetalheVuln?>();
        using var limite = new SemaphoreSlim(8);
        var ids2 = vulnsPorPacote.Values.SelectMany(v => v).Distinct().Take(MaxDetalhes).ToList();
        await Task.WhenAll(ids2.Select(async id =>
        {
            await limite.WaitAsync(ct);
            try
            {
                var d = await http.GetFromJsonAsync<DetalheVuln>($"v1/vulns/{Uri.EscapeDataString(id)}", ct);
                lock (detalhes) detalhes[id] = d;
            }
            catch (HttpRequestException)
            {
                lock (detalhes) detalhes[id] = null;
            }
            finally
            {
                limite.Release();
            }
        }));

        var achados = new List<AchadoBruto>();
        foreach (var (p, ids) in vulnsPorPacote)
        {
            foreach (var id in ids)
            {
                detalhes.TryGetValue(id, out var d);
                var sev = SeveridadeDe(d);
                if (p.SoDesenvolvimento && sev > Domain.Severidade.Baixa)
                    sev--;
                var corrigida = VersaoCorrigida(p.Versao, d?.Affected?
                    .Where(a => string.Equals(a.Package?.Name, p.Nome, StringComparison.OrdinalIgnoreCase))
                    .SelectMany(a => a.Ranges ?? [])
                    .SelectMany(rg => rg.Events ?? [])
                    .Select(e => e.Fixed)
                    .OfType<string>()
                    .Where(f => f.Length > 0) ?? []);
                var resumo = d?.Summary ?? "vulnerabilidade conhecida";
                var desc = $"{id}: {resumo}." +
                           (corrigida is null ? " Sem versão corrigida publicada." : $" Corrigido na versão {corrigida}.") +
                           (p.SoDesenvolvimento ? " Dependência só de desenvolvimento (não chega ao usuário)." : "");
                achados.Add(ScannerDeterministico.Novo(RegraSeguranca.Dependencia, sev, p.Arquivo, null,
                    $"{p.Ecossistema} {p.Nome}@{p.Versao}", desc, corrigida is not null, chaveExtra: $"{p.Nome}@{p.Versao}|{id}"));
            }
        }
        return achados;
    }

    /// <summary>
    /// A menor versão corrigida acima da instalada. Uma falha costuma ter correção em várias linhas
    /// (15.5.x, 16.3.x…): para quem está na 16.3.4, "corrigido na 15.5.28" não serve.
    /// </summary>
    public static string? VersaoCorrigida(string instalada, IEnumerable<string> corrigidas)
    {
        var atual = Partes(instalada);
        var lista = corrigidas.Distinct().ToList();
        return lista.Where(f => Comparar(Partes(f), atual) > 0).MinBy(Partes, Comparer<int[]>.Create(Comparar))
            ?? lista.FirstOrDefault();
    }

    static int[] Partes(string v) =>
        v.Split('-', '+')[0].Split('.').Select(x => int.TryParse(x, out var n) ? n : 0).ToArray();

    static int Comparar(int[] a, int[] b)
    {
        for (var i = 0; i < Math.Max(a.Length, b.Length); i++)
        {
            var c = (i < a.Length ? a[i] : 0).CompareTo(i < b.Length ? b[i] : 0);
            if (c != 0)
                return c;
        }
        return 0;
    }

    static Domain.Severidade SeveridadeDe(DetalheVuln? d)
    {
        var s = d?.DatabaseSpecific is { } ds && ds.TryGetProperty("severity", out var v) && v.ValueKind == JsonValueKind.String
            ? v.GetString()?.ToUpperInvariant()
            : null;
        return s switch
        {
            "CRITICAL" => Domain.Severidade.Critica,
            "HIGH" => Domain.Severidade.Alta,
            "MODERATE" or "MEDIUM" => Domain.Severidade.Media,
            "LOW" => Domain.Severidade.Baixa,
            _ => Domain.Severidade.Media,
        };
    }

    static IEnumerable<Pacote> LerNpm(string abs, string rel)
    {
        using var doc = JsonDocument.Parse(File.ReadAllText(abs));
        if (!doc.RootElement.TryGetProperty("packages", out var pkgs))
            yield break;
        foreach (var p in pkgs.EnumerateObject())
        {
            var i = p.Name.LastIndexOf("node_modules/", StringComparison.Ordinal);
            if (i < 0 || !p.Value.TryGetProperty("version", out var ver) || ver.ValueKind != JsonValueKind.String)
                continue;
            var dev = p.Value.TryGetProperty("dev", out var dv) && dv.ValueKind == JsonValueKind.True;
            yield return new Pacote("npm", p.Name[(i + "node_modules/".Length)..], ver.GetString()!, rel, dev);
        }
    }

    static IEnumerable<Pacote> LerNuget(string abs, string rel)
    {
        var x = XDocument.Load(abs);
        var props = x.Descendants()
            .Where(e => e.Parent?.Name.LocalName == "PropertyGroup" && !e.HasElements)
            .GroupBy(e => e.Name.LocalName)
            .ToDictionary(g => g.Key, g => g.Last().Value.Trim());
        foreach (var e in x.Descendants().Where(e => e.Name.LocalName is "PackageVersion" or "PackageReference"))
        {
            var nome = e.Attribute("Include")?.Value;
            var ver = e.Attribute("Version")?.Value ?? e.Element(e.Name.Namespace + "Version")?.Value;
            if (string.IsNullOrWhiteSpace(nome) || string.IsNullOrWhiteSpace(ver))
                continue;
            ver = Variavel().Replace(ver, m => props.GetValueOrDefault(m.Groups[1].Value, m.Value));
            if (ver.Contains("$(") || ver.Contains('[') || ver.Contains('*'))
                continue;
            var dev = string.Equals(e.Element(e.Name.Namespace + "PrivateAssets")?.Value ?? e.Attribute("PrivateAssets")?.Value, "all", StringComparison.OrdinalIgnoreCase);
            yield return new Pacote("NuGet", nome, ver, rel, dev);
        }
    }

    static IEnumerable<Pacote> LerPip(string abs, string rel)
    {
        foreach (var linha in File.ReadLines(abs))
        {
            var m = Pip().Match(linha);
            if (m.Success)
                yield return new Pacote("PyPI", m.Groups[1].Value, m.Groups[2].Value, rel, false);
        }
    }

    [GeneratedRegex(@"\$\(([A-Za-z0-9_]+)\)")]
    private static partial Regex Variavel();

    [GeneratedRegex(@"^\s*([A-Za-z0-9_.\-]+)\s*==\s*([A-Za-z0-9_.\-]+)")]
    private static partial Regex Pip();

    sealed class RespostaLote
    {
        [JsonPropertyName("results")] public List<ResultadoLote>? Results { get; set; }
    }

    sealed class ResultadoLote
    {
        [JsonPropertyName("vulns")] public List<VulnId>? Vulns { get; set; }
    }

    sealed class VulnId
    {
        [JsonPropertyName("id")] public string Id { get; set; } = "";
    }

    sealed class DetalheVuln
    {
        [JsonPropertyName("summary")] public string? Summary { get; set; }
        [JsonPropertyName("affected")] public List<Afetado>? Affected { get; set; }
        [JsonPropertyName("database_specific")] public JsonElement? DatabaseSpecific { get; set; }
    }

    sealed class Afetado
    {
        [JsonPropertyName("package")] public PacoteOsv? Package { get; set; }
        [JsonPropertyName("ranges")] public List<Faixa>? Ranges { get; set; }
    }

    sealed class PacoteOsv
    {
        [JsonPropertyName("name")] public string? Name { get; set; }
    }

    sealed class Faixa
    {
        [JsonPropertyName("events")] public List<Evento>? Events { get; set; }
    }

    sealed class Evento
    {
        [JsonPropertyName("fixed")] public string? Fixed { get; set; }
    }
}
