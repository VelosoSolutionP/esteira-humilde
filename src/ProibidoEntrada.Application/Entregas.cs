using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using ProibidoEntrada.Domain;

namespace ProibidoEntrada.Application;

/// <summary>Mesmas regras do esteira.yml (voltas.avisar_em, voltas.contar), com os padrões de lá.</summary>
public sealed class OpcoesEntregas
{
    public int AvisarEm { get; set; } = 2;
    public string[] Contar { get; set; } = [Volta.Reabriu, Volta.EsteiraBarrou, Volta.Hotfix, Volta.QaReprovou];
    /// <summary>Do ambiente mais baixo para produção.</summary>
    public string[] Ambientes { get; set; } = ["dev", "hml", "main"];
    public string[] Tipos { get; set; } = ["feat", "fix", "hotfix", "chore", "refactor", "perf", "docs", "test"];
}

public static class Volta
{
    public const string Reabriu = "reabriu";
    public const string EsteiraBarrou = "esteira_barrou";
    public const string Hotfix = "hotfix";
    public const string QaReprovou = "qa_reprovou";
}

public sealed record Voltas(int Reabriu, int EsteiraBarrou, int Hotfix, int QaReprovou, int Total);

/// <summary>Uma tarefa (número da branch) num repositório, com a hora em que chegou em cada ambiente.</summary>
public sealed record TarefaEntrega(
    string Repositorio, string Tarefa, string? Dev, string? Tipo, string? Titulo, int? UltimoPr,
    DateTimeOffset? Inicio, DateTimeOffset? PrAberto, DateTimeOffset? EmDev, DateTimeOffset? EmHml, DateTimeOffset? EmProd,
    Voltas Voltas, bool PrecisaAjuda)
{
    /// <summary>Do primeiro commit até abrir o PR.</summary>
    public double? HorasDesenvolvimento => Horas(Inicio, PrAberto);
    /// <summary>Do PR aberto até entrar em dev: revisão e esteira.</summary>
    public double? HorasRevisao => Horas(PrAberto, EmDev);
    /// <summary>Esperando em dev até ser promovida para hml.</summary>
    public double? HorasAteHml => Horas(EmDev, EmHml);
    /// <summary>Em hml (homologação do QA) até ir para produção.</summary>
    public double? HorasHomologacao => Horas(EmHml, EmProd);
    /// <summary>Do primeiro commit até produção (lead time da tarefa).</summary>
    public double? HorasTotal => Horas(Inicio, EmProd);
    public string Situacao => EmProd is not null ? "Em produção" : EmHml is not null ? "Em homologação" : EmDev is not null ? "Em dev" : "Em desenvolvimento";

    static double? Horas(DateTimeOffset? de, DateTimeOffset? ate) =>
        de is { } a && ate is { } b && b >= a ? Math.Round((b - a).TotalHours, 1) : null;
}

public sealed record DevEntrega(
    string Dev, int Tarefas, int EmProducao, double? MedianaHorasAteDev, double? MedianaHorasAteHml,
    double? MedianaHorasAteProd, int Voltas, int PrecisamAjuda);

/// <summary>As quatro métricas DORA no período, com a faixa de referência (relatório DORA 2023).</summary>
public sealed record Dora(
    int DeploysProducao, double DeploysPorSemana, string FaixaFrequencia,
    double? LeadTimeHoras, string FaixaLeadTime,
    int Hotfixes, double? TaxaFalha, string FaixaTaxaFalha,
    double? RestauracaoHoras, string FaixaRestauracao);

public sealed record Etapa(string Nome, string Explicacao, double? MedianaHoras, int Amostras);

public sealed record ResumoEntregas(
    DateTimeOffset Desde, int Dias, IReadOnlyList<string> Repositorios, Dora Dora, IReadOnlyList<Etapa> Etapas,
    IReadOnlyList<TarefaEntrega> Tarefas, IReadOnlyList<DevEntrega> Devs, int AvisarEm, IReadOnlyList<string> Contar);

/// <summary>Falha do QA num caso da história com este código (o código da história é o número da tarefa).</summary>
public sealed record FalhaQa(string Codigo, DateTimeOffset Em);

public static partial class CalculoEntregas
{
    [GeneratedRegex(@"^(?<tipo>[a-z]+)/(?<dev>[A-Za-z0-9._-]+)/(?<tarefa>[A-Za-z0-9._-]+)$")]
    private static partial Regex Branch();

    /// <summary>tipo/dev/tarefa a partir da branch (igual ao .github/scripts/tarefa.py).</summary>
    public static (string Tipo, string Dev, string Tarefa)? LerBranch(string? branch, IReadOnlyCollection<string> tipos)
    {
        var m = Branch().Match(branch ?? "");
        return m.Success && tipos.Contains(m.Groups["tipo"].Value)
            ? (m.Groups["tipo"].Value, m.Groups["dev"].Value, m.Groups["tarefa"].Value)
            : null;
    }

    /// <summary>Uma linha do registro da esteira em evento. Linha que não dá para ler volta null (não derruba o resto).</summary>
    public static EventoEntrega? LerLinha(string repositorio, string linha, OpcoesEntregas o, DateTimeOffset agora)
    {
        try
        {
            using var doc = JsonDocument.Parse(linha);
            var r = doc.RootElement;
            string? S(string n) => r.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
            DateTimeOffset? D(string n) => DateTimeOffset.TryParse(S(n), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var d) ? d : null;
            int? I(string n) => r.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetInt32() : null;

            if (S("hash") is not { Length: > 0 } hash || S("ambiente") is not { } ambiente || D("quando") is not { } quando)
                return null;
            var origem = S("origem");
            var daBranch = LerBranch(origem, o.Tipos);
            var tarefa = S("tarefa") ?? daBranch?.Tarefa;
            var chegaram = r.TryGetProperty("chegaram", out var ch) && ch.ValueKind == JsonValueKind.Array
                ? ch.EnumerateArray().Select(c => c.TryGetProperty("tarefa", out var t) ? t.GetString() : null).OfType<string>().ToList()
                : tarefa is null ? [] : [tarefa];
            return new EventoEntrega
            {
                Repositorio = Cortar(repositorio, 200)!,
                Hash = Cortar(hash, 64)!,
                Ambiente = Cortar(ambiente, 60)!,
                Commit = Cortar(S("commit") ?? "", 64)!,
                Quando = quando,
                Pr = I("pr"),
                Titulo = Cortar(S("titulo"), 300),
                Autor = Cortar(S("autor"), 100),
                Quem = Cortar(S("quem"), 100),
                Origem = Cortar(origem, 200),
                Tarefa = Cortar(tarefa, 60),
                Dev = Cortar(S("dev") ?? daBranch?.Dev, 100),
                Tipo = Cortar(S("tipo") ?? daBranch?.Tipo, 20),
                PrAbertoEm = D("pr_aberto_em"),
                PrimeiroCommitEm = D("primeiro_commit_em"),
                EsteiraFalhas = I("esteira_falhas") ?? 0,
                Excecao = r.TryGetProperty("excecao", out var ex) && ex.ValueKind == JsonValueKind.True,
                Chegaram = Cortar(string.Join(',', chegaram.Select(c => c.Replace(",", ""))), 4000)!,
                RecebidoEm = agora,
            };
        }
        catch (JsonException)
        {
            return null;
        }
    }

    public static Voltas ContarVoltas(IReadOnlyList<EventoEntrega> daTarefa, IEnumerable<EventoEntrega> todosDoRepo,
        string tarefa, IEnumerable<FalhaQa> qa, OpcoesEntregas o)
    {
        var prod = o.Ambientes[^1];
        var primeiroProd = todosDoRepo.Where(e => e.Ambiente == prod && Chegou(e, tarefa)).Select(e => (DateTimeOffset?)e.Quando).Min();
        var reabriu = Math.Max(0, daTarefa.Count(e => e.Ambiente == o.Ambientes[0] && e.Pr is not null) - 1);
        var esteira = daTarefa.Sum(e => e.EsteiraFalhas);
        var hotfix = daTarefa.Count(e => e.Tipo == "hotfix" && primeiroProd is { } p && e.Quando > p);
        var qaReprovou = qa.Count(f => string.Equals(f.Codigo, tarefa, StringComparison.OrdinalIgnoreCase));
        var total = (o.Contar.Contains(Volta.Reabriu) ? reabriu : 0) + (o.Contar.Contains(Volta.EsteiraBarrou) ? esteira : 0)
                    + (o.Contar.Contains(Volta.Hotfix) ? hotfix : 0) + (o.Contar.Contains(Volta.QaReprovou) ? qaReprovou : 0);
        return new Voltas(reabriu, esteira, hotfix, qaReprovou, total);
    }

    public static bool Chegou(EventoEntrega e, string tarefa) =>
        e.Chegaram.Split(',', StringSplitOptions.RemoveEmptyEntries).Contains(tarefa, StringComparer.Ordinal);

    public static ResumoEntregas Calcular(IReadOnlyList<EventoEntrega> eventos, IReadOnlyList<FalhaQa> qa,
        OpcoesEntregas o, DateTimeOffset agora, int dias)
    {
        var desde = agora.AddDays(-dias);
        var (amDev, amProd) = (o.Ambientes[0], o.Ambientes[^1]);
        var amHml = o.Ambientes.Length > 2 ? o.Ambientes[^2] : null;
        var tarefas = new List<TarefaEntrega>();

        foreach (var repo in eventos.GroupBy(e => e.Repositorio))
        {
            var doRepo = repo.OrderBy(e => e.Quando).ToList();
            var nomes = doRepo.Where(e => e.Tarefa is not null).Select(e => e.Tarefa!)
                .Concat(doRepo.SelectMany(e => e.Chegaram.Split(',', StringSplitOptions.RemoveEmptyEntries))).Distinct();
            foreach (var t in nomes)
            {
                var proprios = doRepo.Where(e => e.Tarefa == t).ToList();
                DateTimeOffset? Chegada(string? amb) => amb is null ? null
                    : doRepo.Where(e => e.Ambiente == amb && Chegou(e, t)).Select(e => (DateTimeOffset?)e.Quando).Min();
                var emDev = Chegada(amDev);
                var emHml = Chegada(amHml);
                var emProd = Chegada(amProd);
                var ultimaAtividade = new[] { emProd, emHml, emDev }.Concat(proprios.Select(e => (DateTimeOffset?)e.Quando)).Max();
                if (ultimaAtividade is null || ultimaAtividade < desde)
                    continue;
                var voltas = ContarVoltas(proprios, doRepo, t, qa, o);
                var ultimo = proprios.LastOrDefault();
                tarefas.Add(new TarefaEntrega(
                    repo.Key, t, proprios.Select(e => e.Dev).LastOrDefault(d => d is not null),
                    proprios.Select(e => e.Tipo).FirstOrDefault(d => d is not null), ultimo?.Titulo, ultimo?.Pr,
                    proprios.Select(e => e.PrimeiroCommitEm ?? e.PrAbertoEm).Where(d => d is not null).Min(),
                    proprios.Select(e => e.PrAbertoEm).Where(d => d is not null).Min(),
                    emDev, emHml, emProd, voltas, voltas.Total >= o.AvisarEm));
            }
        }
        tarefas = tarefas.OrderByDescending(x => x.PrecisaAjuda).ThenByDescending(x => x.EmProd ?? x.EmHml ?? x.EmDev ?? x.PrAberto).ToList();

        var devs = tarefas.Where(x => x.Dev is not null).GroupBy(x => x.Dev!)
            .Select(g => new DevEntrega(g.Key, g.Count(), g.Count(x => x.EmProd is not null),
                Mediana(g.Select(x => Somar(x.HorasDesenvolvimento, x.HorasRevisao))),
                Mediana(g.Select(x => Somar(x.HorasDesenvolvimento, x.HorasRevisao, x.HorasAteHml))),
                Mediana(g.Select(x => x.HorasTotal)),
                g.Sum(x => x.Voltas.Total), g.Count(x => x.PrecisaAjuda)))
            .OrderByDescending(d => d.PrecisamAjuda).ThenBy(d => d.Dev, StringComparer.Ordinal).ToList();

        var etapas = new List<Etapa>
        {
            Etapa("Desenvolvimento", "Do primeiro commit até abrir o PR", tarefas.Select(x => x.HorasDesenvolvimento)),
            Etapa("Revisão e esteira", $"Do PR aberto até entrar em {amDev}", tarefas.Select(x => x.HorasRevisao)),
        };
        if (amHml is not null)
        {
            etapas.Add(Etapa($"Espera em {amDev}", $"De {amDev} até ser promovida para {amHml}", tarefas.Select(x => x.HorasAteHml)));
            etapas.Add(Etapa("Homologação", $"De {amHml} até {amProd} (validação do QA e liberação)", tarefas.Select(x => x.HorasHomologacao)));
        }
        etapas.Add(Etapa("Total", $"Do primeiro commit até {amProd}", tarefas.Select(x => x.HorasTotal)));

        return new ResumoEntregas(desde, dias, eventos.Select(e => e.Repositorio).Distinct().Order(StringComparer.Ordinal).ToList(),
            CalcularDora(eventos, tarefas, amProd, desde, dias), etapas, tarefas, devs, o.AvisarEm, o.Contar);
    }

    static Dora CalcularDora(IReadOnlyList<EventoEntrega> eventos, IReadOnlyList<TarefaEntrega> tarefas, string prod, DateTimeOffset desde, int dias)
    {
        var deploys = eventos.Where(e => e.Ambiente == prod && e.Quando >= desde && e.Chegaram.Length > 0).ToList();
        var porSemana = Math.Round(deploys.Count / (dias / 7.0), 2);
        var lead = Mediana(tarefas.Where(t => t.EmProd >= desde).Select(t => t.HorasTotal));
        var hotfixes = deploys.Where(e => e.Tipo == "hotfix").ToList();
        double? taxa = deploys.Count == 0 ? null : Math.Round(100.0 * hotfixes.Count / deploys.Count, 1);
        // Tempo de restauração: do primeiro commit do hotfix até ele estar em produção.
        var restauracao = Mediana(hotfixes.Select(h => (h.PrimeiroCommitEm ?? h.PrAbertoEm) is { } ini && h.Quando >= ini
            ? (double?)Math.Round((h.Quando - ini).TotalHours, 1) : null));
        return new Dora(
            deploys.Count, porSemana,
            porSemana >= 7 ? "Elite" : porSemana >= 1 ? "Alta" : porSemana >= 0.25 ? "Média" : "Baixa",
            lead, lead is null ? "Sem dado" : lead < 24 ? "Elite" : lead < 24 * 7 ? "Alta" : lead < 24 * 30 ? "Média" : "Baixa",
            hotfixes.Count, taxa, taxa is null ? "Sem dado" : taxa <= 5 ? "Elite" : taxa <= 10 ? "Alta" : taxa <= 15 ? "Média" : "Baixa",
            restauracao, restauracao is null ? "Sem dado" : restauracao < 1 ? "Elite" : restauracao < 24 ? "Alta" : restauracao < 24 * 7 ? "Média" : "Baixa");
    }

    static Etapa Etapa(string nome, string explicacao, IEnumerable<double?> horas)
    {
        var lista = horas.OfType<double>().ToList();
        return new Etapa(nome, explicacao, Mediana(lista.Select(h => (double?)h)), lista.Count);
    }

    static double? Somar(params double?[] partes) => partes.All(p => p is not null) ? partes.Sum() : null;

    public static double? Mediana(IEnumerable<double?> valores)
    {
        var v = valores.OfType<double>().Order().ToList();
        if (v.Count == 0) return null;
        var meio = v.Count / 2;
        return Math.Round(v.Count % 2 == 1 ? v[meio] : (v[meio - 1] + v[meio]) / 2, 1);
    }

    static string? Cortar(string? s, int max) => s is null ? null : s.Length <= max ? s : s[..max];
}

/// <summary>Leitura do banco e aviso ao tech lead/gestor quando o QA faz uma tarefa atingir o limite de voltas.</summary>
public sealed class ServicoEntregas(IAppDb db, OpcoesEntregas o, TimeProvider relogio, IAvisos? avisos = null)
{
    public const int MaxLinhasPorInventario = 20_000;

    public async Task<ResumoEntregas> Resumo(string? repositorio, int dias, CancellationToken ct)
    {
        dias = Math.Clamp(dias, 7, 365);
        var eventos = await db.EventosEntrega.Where(e => repositorio == null || e.Repositorio == repositorio)
            .OrderBy(e => e.Quando).AsNoTracking().ToListAsync(ct);
        return CalculoEntregas.Calcular(eventos, await FalhasQa(ct), o, relogio.GetUtcNow(), dias);
    }

    async Task<List<FalhaQa>> FalhasQa(CancellationToken ct) =>
        await (from e in db.Execucoes
               join c in db.Casos on e.CasoId equals c.Id
               join h in db.Historias on c.HistoriaId equals h.Id
               where e.Tipo == TipoExecucao.Normal && e.Resultado == ResultadoExecucao.Falhou
               select new FalhaQa(h.Codigo, e.Em)).ToListAsync(ct);

    /// <summary>Guarda cada linha do registro da esteira uma vez só (pelo hash). Devolve quantas eram novas.</summary>
    public async Task<int> Importar(IEnumerable<(string Repositorio, IReadOnlyList<string> Linhas)> repos, CancellationToken ct)
    {
        var agora = relogio.GetUtcNow();
        var novos = 0;
        foreach (var (repo, linhas) in repos)
        {
            if (linhas.Count == 0) continue;
            var conhecidos = (await db.EventosEntrega.Where(e => e.Repositorio == repo).Select(e => e.Hash).ToListAsync(ct)).ToHashSet();
            foreach (var linha in linhas)
            {
                if (CalculoEntregas.LerLinha(repo, linha, o, agora) is { } e && conhecidos.Add(e.Hash))
                {
                    db.EventosEntrega.Add(e);
                    novos++;
                }
            }
        }
        return novos;
    }

    /// <summary>Chamado depois de uma reprovação do QA: se a tarefa atingiu o limite agora, avisa.</summary>
    public async Task DepoisDaReprovacao(string codigoHistoria, CancellationToken ct)
    {
        if (avisos is null || !o.Contar.Contains(Volta.QaReprovou)) return;
        var eventos = await db.EventosEntrega.AsNoTracking().ToListAsync(ct);
        var qa = await FalhasQa(ct);
        foreach (var repo in eventos.GroupBy(e => e.Repositorio))
        {
            var daTarefa = repo.Where(e => string.Equals(e.Tarefa, codigoHistoria, StringComparison.OrdinalIgnoreCase)).OrderBy(e => e.Quando).ToList();
            if (daTarefa.Count == 0) continue;
            var v = CalculoEntregas.ContarVoltas(daTarefa, repo, daTarefa[0].Tarefa!, qa, o);
            // Esta reprovação é uma volta nova: avisa se com ela a tarefa chegou ou passou do limite.
            if (v.Total >= o.AvisarEm)
                await avisos.TarefaPrecisaDeAjuda(repo.Key, daTarefa[0].Tarefa!, daTarefa.Select(e => e.Dev).LastOrDefault(d => d is not null), v, ct);
        }
    }
}

public interface IAvisos
{
    Task TarefaPrecisaDeAjuda(string repositorio, string tarefa, string? dev, Voltas voltas, CancellationToken ct);
}
