using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using ProibidoEntrada.Contratos;
using ProibidoEntrada.Domain;

namespace ProibidoEntrada.Application;

/// <summary>Preço por milhão de tokens. Escrita de cache: 1,25× a entrada (5 min) ou 2× (1 h).</summary>
public sealed record PrecoModelo(string Prefixo, decimal Entrada, decimal Saida, decimal CacheLeitura);

public sealed class OpcoesIa
{
    /// <summary>
    /// Tabela da API da Anthropic (USD por milhão de tokens), conferida em 07/12/2026. Preço muda: confira em
    /// https://claude.com/pricing e sobrescreva em Ia:Precos. Vale o prefixo mais longo que casar com o modelo.
    /// </summary>
    public List<PrecoModelo> Precos { get; set; } =
    [
        new("claude-fable-5-2", 8m, 40m, 0.20m),
        new("claude-mythos-5-2", 8m, 40m, 0.20m),
        new("claude-fable-5-1", 10m, 50m, 0.25m),
        new("claude-mythos-5-1", 10m, 50m, 0.25m),
        new("claude-fable-5", 10m, 50m, 1m),
        new("claude-mythos-5", 10m, 50m, 1m),
        new("claude-opus-5-5", 4m, 20m, 0.20m),
        new("claude-opus-5", 5m, 25m, 0.50m),
        new("claude-opus-4", 5m, 25m, 0.50m),
        new("claude-sonnet-5-5", 2m, 10m, 0.10m),
        new("claude-sonnet-5", 2m, 10m, 0.20m),
        new("claude-sonnet-4", 3m, 15m, 0.30m),
        new("claude-haiku-5-5", 0.10m, 0.50m, 0.01m),
        new("claude-haiku-4-5", 1m, 5m, 0.10m),
    ];

    /// <summary>"api" (paga por token) ou "assinatura" (plano por dev). Vazio: o painel não compara com plano.</summary>
    public string? Cobranca { get; set; }

    /// <summary>Quanto a empresa paga por dev por mês no plano atual, em dólar.</summary>
    public decimal? PlanoMensalUsdPorDev { get; set; }
}

public sealed record TokensModelo(string Modelo, long Entrada, long Saida, long CacheEscrita5m, long CacheEscrita1h, long CacheLeitura);

/// <summary>O que a máquina do dev manda no fim de cada sessão. Só números: o texto dos prompts não vem.</summary>
public sealed record SessaoRecebida(
    string Ferramenta, string SessaoId, string? Repositorio, string? Branch,
    DateTimeOffset Inicio, DateTimeOffset Fim, double MinutosAtivos,
    List<TokensModelo>? Modelos, decimal? CustoUsd,
    int Prompts, int PromptsCurtos, int PromptsSemContexto, int Correcoes, int Interrupcoes,
    int UsosDeFerramenta, int Subagentes, int Skills, bool UsouPlano, int Compactacoes);

public sealed record ChaveIaCriada(Guid Id, string Dev, string Chave);

public sealed record ChaveIaResumo(Guid Id, string Dev, DateTimeOffset CriadaEm, DateTimeOffset? UsadaEm, bool Revogada);

public sealed record TotaisIa(
    int Sessoes, int Devs, decimal CustoUsd, double Horas, int? NotaPrompt, double? CachePct,
    decimal? CustoPorTarefaMediana, int TarefasComIa, int SessoesSemTarefa);

public sealed record ModeloIa(string Modelo, int Sessoes, decimal CustoUsd);

public sealed record TarefaIa(
    string? Repositorio, string Tarefa, string? Dev, int Sessoes, double Horas, decimal CustoUsd, int? NotaPrompt,
    int Correcoes, int Voltas, string? Situacao, bool PrecisaAjuda);

public sealed record DevIa(
    string Dev, int Sessoes, int Tarefas, double Horas, decimal CustoUsd, decimal CustoProjetado30Dias, int? NotaPrompt,
    double CorrecoesPorSessao, int Subagentes, int Skills, int SessoesComPlano, double? CachePct, int TarefasQueVoltaram);

public sealed record GovernancaRepo(
    string Repositorio, bool Instrucoes, IReadOnlyList<string> ArquivosDeInstrucao, int Skills, int Subagentes, int Comandos,
    bool Hooks, bool Mcp, int Nota, int Sessoes);

public sealed record Recomendacao(string Prioridade, string Tipo, string Titulo, string Porque, string Acao);

public sealed record ResumoIa(
    DateTimeOffset Desde, int Dias, TotaisIa Totais, IReadOnlyList<Recomendacao> Recomendacoes,
    IReadOnlyList<TarefaIa> Tarefas, IReadOnlyList<DevIa> Devs, IReadOnlyList<ModeloIa> Modelos,
    IReadOnlyList<GovernancaRepo> Governanca, string? Cobranca, decimal? PlanoMensalUsdPorDev);

public static partial class CalculoIa
{
    public static readonly string[] Ferramentas = ["claude-code", "copilot", "cursor", "chatgpt", "outra"];

    public static PrecoModelo? Preco(string? modelo, OpcoesIa o) =>
        string.IsNullOrEmpty(modelo) ? null
        : o.Precos.Where(p => modelo.StartsWith(p.Prefixo, StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(p => p.Prefixo.Length).FirstOrDefault();

    public static decimal Custo(TokensModelo t, OpcoesIa o)
    {
        if (Preco(t.Modelo, o) is not { } p)
            return 0m;
        const decimal M = 1_000_000m;
        return (t.Entrada * p.Entrada + t.Saida * p.Saida + t.CacheEscrita5m * p.Entrada * 1.25m
                + t.CacheEscrita1h * p.Entrada * 2m + t.CacheLeitura * p.CacheLeitura) / M;
    }

    /// <summary>
    /// Nota do jeito de pedir (0 a 100), feita só das contagens: pedido curto demais, pedido sem contexto
    /// (sem arquivo, erro ou critério), correção ("não era isso", "desfaz") e interrupção pesam contra.
    /// </summary>
    public static int NotaPrompt(int prompts, int curtos, int semContexto, int correcoes, int interrupcoes)
    {
        if (prompts <= 0)
            return 0;
        double p = prompts;
        var nota = 100 - 30 * curtos / p - 25 * semContexto / p
                   - 30 * Math.Min(1, 2 * correcoes / p) - 15 * Math.Min(1, 2 * interrupcoes / p);
        return (int)Math.Round(Math.Clamp(nota, 0, 100));
    }

    /// <summary>git@github.com:org/app.git, https://github.com/org/app → org/app.</summary>
    public static string? NormalizarRepo(string? remoto)
    {
        if (string.IsNullOrWhiteSpace(remoto))
            return null;
        remoto = remoto.Trim();
        // "org/app" já é o caminho; só tem host quando vem com esquema (https://), usuário (git@) ou "host:caminho".
        var temHost = remoto.Contains("://", StringComparison.Ordinal) || remoto.Contains('@') || remoto.Contains(':');
        var m = temHost ? Remoto().Match(remoto) : Match.Empty;
        var caminho = m.Success ? m.Groups["caminho"].Value : remoto;
        caminho = caminho.Trim('/');
        if (caminho.EndsWith(".git", StringComparison.OrdinalIgnoreCase))
            caminho = caminho[..^4];
        caminho = caminho.Replace("/_git/", "/", StringComparison.Ordinal);
        return caminho.Length is 0 or > 200 ? null : caminho;
    }

    [GeneratedRegex(@"^(?:[a-z+]+://)?(?:[^@/]+@)?[^/:]+[:/](?:v3/)?(?<caminho>.+)$", RegexOptions.IgnoreCase)]
    private static partial Regex Remoto();

    public static int? Media(IEnumerable<(int Nota, int Peso)> notas)
    {
        var l = notas.Where(n => n.Peso > 0).ToList();
        var peso = l.Sum(n => n.Peso);
        return peso == 0 ? null : (int)Math.Round(l.Sum(n => (double)n.Nota * n.Peso) / peso);
    }

    public static double? CachePct(IEnumerable<SessaoIa> s)
    {
        var l = s.ToList();
        double total = l.Sum(x => x.TokensEntrada + x.TokensCacheEscrita + x.TokensCacheLeitura);
        return total == 0 ? null : Math.Round(100 * l.Sum(x => x.TokensCacheLeitura) / total, 1);
    }

    static bool EhInstrucao(string c) =>
        c is "CLAUDE.md" or "AGENTS.md" or ".claude/CLAUDE.md" or ".cursorrules" or ".github/copilot-instructions.md"
        || c.StartsWith(".github/instructions/", StringComparison.Ordinal) || c.StartsWith(".cursor/rules/", StringComparison.Ordinal);

    public static GovernancaRepo Governanca(string repo, IReadOnlyCollection<string> arquivos, int sessoes)
    {
        var instrucoes = arquivos.Where(EhInstrucao).ToList();
        int Em(string pasta) => arquivos.Count(a => a.StartsWith(pasta, StringComparison.Ordinal));
        var skills = Em(".claude/skills/");
        var agentes = Em(".claude/agents/");
        var comandos = Em(".claude/commands/") + Em(".github/prompts/");
        var hooks = arquivos.Contains(".claude/settings.json");
        var mcp = arquivos.Contains(".mcp.json");
        var nota = (instrucoes.Count > 0 ? 2 : 0) + (skills > 0 ? 1 : 0) + (agentes + comandos > 0 ? 1 : 0) + (hooks || mcp ? 1 : 0);
        return new GovernancaRepo(repo, instrucoes.Count > 0, instrucoes, skills, agentes, comandos, hooks, mcp, nota, sessoes);
    }

    // O container roda com globalização invariante (sem pt-BR instalado): a vírgula é posta na mão.
    static string Dolar(decimal v) => v.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture).Replace('.', ',');
    static string Num(double v) => v.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture).Replace('.', ',');
    static string Lista(IEnumerable<string> l, int max = 4)
    {
        var x = l.ToList();
        return string.Join(", ", x.Take(max)) + (x.Count > max ? $" e mais {x.Count - max}" : "");
    }

    /// <summary>
    /// O que a empresa pode fazer para a IA que já usa render mais. Não sugere trocar de ferramenta:
    /// sugere governança, jeito de pedir, orquestração, modelo certo para cada tarefa, plano e, por último, assessoria.
    /// </summary>
    public static List<Recomendacao> Recomendar(
        IReadOnlyList<SessaoIa> sessoes, IReadOnlyList<TarefaIa> tarefas, IReadOnlyList<DevIa> devs,
        IReadOnlyList<GovernancaRepo> governanca, IReadOnlyCollection<string> devsDaEsteira, OpcoesIa o, int avisarEm)
    {
        var r = new List<Recomendacao>();
        if (sessoes.Count == 0)
        {
            r.Add(new("Media", "Medição", "Ainda não chegou nenhuma sessão de IA",
                "Sem medir não dá para saber quanto a IA custa por tarefa nem onde ela está atrapalhando.",
                "Gere uma chave por dev nesta tela e instale o gancho do Claude Code (ou registre as sessões de Copilot/Cursor/ChatGPT com o pe-ia)."));
            return r;
        }

        // Governança: repositório usado com IA e sem arquivo de instrução.
        var semInstrucao = governanca.Where(g => g.Sessoes > 0 && !g.Instrucoes).Select(g => g.Repositorio).ToList();
        if (semInstrucao.Count > 0)
            r.Add(new("Alta", "Governança", "Repositório usado com IA sem arquivo de instruções",
                $"{Lista(semInstrucao)}: a IA começa cada sessão sem saber como o projeto roda, testa e é organizado. Isso vira pedido repetido, correção e retrabalho.",
                "Crie um CLAUDE.md (ou AGENTS.md / .github/copilot-instructions.md) curto: como rodar, como testar, padrões do time, o que não mexer. Versione junto com o código."));

        var semSkill = governanca.Where(g => g.Sessoes >= 10 && g.Skills == 0).Select(g => g.Repositorio).ToList();
        if (semSkill.Count > 0)
            r.Add(new("Media", "Governança", "Muito uso de IA e nenhuma skill",
                $"{Lista(semSkill)} tiveram 10 ou mais sessões no período e nenhuma skill em .claude/skills. Tarefa que se repete (criar endpoint, migration, tela, teste) está sendo explicada do zero toda vez.",
                "Transforme as 2 ou 3 tarefas mais repetidas em skills (passo a passo + exemplos do próprio repositório). Comandos e subagentes de revisão também entram aqui."));

        var semGancho = governanca.Where(g => g.Sessoes >= 10 && !g.Hooks).Select(g => g.Repositorio).ToList();
        if (semGancho.Count > 0)
            r.Add(new("Baixa", "Governança", "Sem ganchos que conferem o trabalho da IA",
                $"{Lista(semGancho)} não têm .claude/settings.json versionado. Ninguém garante que a IA rodou teste e formatação antes de dizer que terminou.",
                "Versione um .claude/settings.json com hook que roda build/teste ao terminar e permissões do time (o que a IA pode e não pode executar)."));

        // Jeito de pedir.
        var notaBaixa = devs.Where(d => d.Sessoes >= 3 && d.NotaPrompt is < 60).OrderBy(d => d.NotaPrompt).ToList();
        if (notaBaixa.Count > 0)
            r.Add(new("Alta", "Prompt", "Pedidos curtos, sem contexto e muita correção",
                $"{Lista(notaBaixa.Select(d => $"{d.Dev} (nota {d.NotaPrompt}, {Num(d.CorrecoesPorSessao)} correções por sessão)"))}. Pedido vago faz a IA chutar; cada correção é tempo e token jogados fora.",
                "Treino rápido de prompt: dizer o arquivo, o erro e o critério de pronto; pedir plano antes de código em tarefa grande; uma tarefa por sessão."));

        // Tarefa que voltou e consumiu muita IA: a IA não está resolvendo.
        var custos = tarefas.Where(t => t.CustoUsd > 0).Select(t => t.CustoUsd).Order().ToList();
        var mediana = custos.Count == 0 ? 0m : custos[custos.Count / 2];
        var travadas = tarefas.Where(t => t.Voltas >= avisarEm && t.CustoUsd >= Math.Max(mediana * 2, 0.01m)).ToList();
        if (travadas.Count > 0)
            r.Add(new("Alta", "Orquestração", "Tarefa que voltou e gastou muita IA",
                $"{Lista(travadas.Select(t => $"{t.Tarefa} ({t.Voltas} voltas, US$ {Dolar(t.CustoUsd)})"))}. Mais IA não está resolvendo; o problema costuma ser requisito ou arquitetura.",
                "Tech lead senta com o dev 30 minutos, reescreve o critério de aceite e quebra a tarefa. Depois disso a IA volta a render."));

        // Orquestração: tarefa com muitas sessões e nenhum plano/subagente.
        var porTarefa = sessoes.Where(s => s.Tarefa is not null).GroupBy(s => (s.Repositorio, s.Tarefa)).ToList();
        var semOrquestracao = porTarefa.Where(g => g.Count() >= 4 && !g.Any(s => s.UsouPlano || s.Subagentes > 0)).Select(g => g.Key.Tarefa!).ToList();
        if (semOrquestracao.Count > 0)
            r.Add(new("Media", "Orquestração", "Tarefa grande feita no braço, sessão após sessão",
                $"{Lista(semOrquestracao)}: 4 ou mais sessões sem modo plano e sem subagente. A IA perde o contexto a cada sessão nova.",
                "Comece tarefa grande no modo plano, aprove o plano, e use subagentes para pesquisa e revisão. Guarde o plano no PR."));

        var compactando = sessoes.Count(s => s.Compactacoes > 0);
        if (compactando >= Math.Max(3, sessoes.Count / 4))
            r.Add(new("Baixa", "Orquestração", "Sessões longas demais",
                $"{compactando} de {sessoes.Count} sessões precisaram compactar a conversa. Depois de compactar a IA esquece detalhes e volta a errar.",
                "Uma tarefa por sessão; para tarefa longa, plano salvo em arquivo e subagentes para as partes."));

        // Cache.
        if (CachePct(sessoes) is { } cache && cache < 60)
            r.Add(new("Media", "Custo", "Pouco reaproveitamento de cache",
                $"Só {Num(cache)}% da entrada veio do cache. Entrada fora do cache custa de 10 a 40 vezes mais que a lida do cache.",
                "Mantenha o CLAUDE.md estável (não gere data/hora nele), evite trocar de modelo no meio da sessão e não abra sessão nova para cada pergunta pequena da mesma tarefa."));

        // Modelo certo para a tarefa (mesma IA, sem trocar de fornecedor).
        var caros = sessoes.Where(s => s.Modelo is { } m && (m.Contains("fable", StringComparison.OrdinalIgnoreCase) || m.Contains("mythos", StringComparison.OrdinalIgnoreCase))).ToList();
        var custoTotal = sessoes.Sum(s => s.CustoUsd);
        var pequenas = caros.Count(s => s.TokensSaida < 20_000);
        if (custoTotal > 0 && caros.Sum(s => s.CustoUsd) / custoTotal > 0.5m && pequenas > caros.Count / 2)
            r.Add(new("Media", "Custo", "Modelo mais caro em tarefa pequena",
                $"Mais da metade do custo é do modelo de topo, e {pequenas} de {caros.Count} dessas sessões foram curtas.",
                "Mesma IA, modelo certo: Opus/Sonnet com esforço médio para o dia a dia; o modelo de topo para arquitetura e bug difícil. Não é trocar de ferramenta."));

        // Plano.
        if (o.PlanoMensalUsdPorDev is { } plano && plano > 0)
        {
            if (string.Equals(o.Cobranca, "api", StringComparison.OrdinalIgnoreCase))
            {
                var acima = devs.Where(d => d.CustoProjetado30Dias > plano).ToList();
                if (acima.Count > 0)
                    r.Add(new("Media", "Plano", "Assinatura por dev pode sair mais barato",
                        $"{Lista(acima.Select(d => $"{d.Dev} (US$ {Dolar(d.CustoProjetado30Dias)}/mês)"))} gastam mais por API do que os US$ {Dolar(plano)} do plano por dev.",
                        "Coloque esses devs num plano por assento e deixe a API para automações (CI, bots)."));
            }
            else
            {
                var muito = devs.Where(d => d.CustoProjetado30Dias > plano * 3).ToList();
                var pouco = devs.Where(d => d.CustoProjetado30Dias < plano * 0.2m && d.Sessoes > 0).ToList();
                if (muito.Count > 0)
                    r.Add(new("Media", "Plano", "Dev usando bem acima do plano",
                        $"{Lista(muito.Select(d => d.Dev))} usam o equivalente a mais de 3× o plano de US$ {Dolar(plano)}. Provavelmente estão batendo no limite e esperando.",
                        "Avalie um plano maior só para esses devs, não para o time todo."));
                if (pouco.Count > 0)
                    r.Add(new("Baixa", "Plano", "Assento pouco usado",
                        $"{Lista(pouco.Select(d => d.Dev))} usam menos de 20% do que o plano custa.",
                        "Antes de cortar o assento, veja se falta treino (nota de prompt) ou governança no repositório dele."));
            }
        }
        else
            r.Add(new("Baixa", "Plano", "Informe o plano para comparar",
                "O custo aqui é o equivalente de API. Sem saber quanto a empresa paga por dev, o painel não diz se vale ampliar ou reduzir o plano.",
                "Configure Ia:Cobranca (api ou assinatura) e Ia:PlanoMensalUsdPorDev."));

        // Adoção.
        var semIa = devsDaEsteira.Except(devs.Select(d => d.Dev), StringComparer.OrdinalIgnoreCase).ToList();
        if (semIa.Count > 0)
            r.Add(new("Baixa", "Adoção", "Dev entregando sem IA medida",
                $"{Lista(semIa)} aparecem na esteira e não têm nenhuma sessão de IA no período.",
                "Gere a chave e instale o gancho. Se ele não usa IA, vale entender por quê antes de cobrar."));

        var altas = r.Count(x => x.Prioridade == "Alta");
        if (altas >= 3)
            r.Add(new("Alta", "Assessoria", "Vale uma assessoria",
                $"{altas} pontos de prioridade alta ao mesmo tempo. Dá para fazer sozinho com o que está aqui, mas leva tempo.",
                "A esteira é gratuita e continua sendo. A assessoria (serviço pago) monta CLAUDE.md, skills e ganchos com o time e treina o jeito de pedir em uma ou duas semanas."));

        var ordem = new Dictionary<string, int> { ["Alta"] = 0, ["Media"] = 1, ["Baixa"] = 2 };
        return r.OrderBy(x => ordem[x.Prioridade]).ToList();
    }
}

/// <summary>Chaves dos devs, sessões recebidas e o resumo da tela de IA.</summary>
public sealed class ServicoIa(IAppDb db, IUsuarioAtual usuario, OpcoesIa o, OpcoesEntregas oe, TimeProvider relogio, ServicoEntregas? entregas = null)
{
    public const string PrefixoChave = "pe_ia_";
    public const int MaxSessoesPorDia = 500;

    void SoLideranca()
    {
        if (usuario.Papel is not (Papel.Dono or Papel.TechLead or Papel.Gestor))
            throw new SemPermissaoException("Só Dono, tech lead ou gestor cuida das chaves de IA.");
    }

    public async Task<ChaveIaCriada> CriarChave(string dev, CancellationToken ct)
    {
        SoLideranca();
        dev = dev.Trim();
        if (!Regex.IsMatch(dev, "^[A-Za-z0-9._-]{1,80}$"))
            throw new RegraVioladaException("Informe o login do dev como aparece na branch (letras, números, ponto, hífen ou sublinhado).");
        var segredo = PrefixoChave + Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(32));
        var c = new ChaveIa
        {
            Dev = dev,
            SegredoHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(segredo))),
            CriadaPor = usuario.Id ?? Guid.Empty,
            CriadaEm = relogio.GetUtcNow(),
        };
        db.ChavesIa.Add(c);
        await db.SaveChangesAsync(ct);
        return new ChaveIaCriada(c.Id, dev, $"{c.Id}.{segredo}");
    }

    public async Task<List<ChaveIaResumo>> Chaves(CancellationToken ct)
    {
        SoLideranca();
        return await db.ChavesIa.OrderBy(c => c.Dev).ThenBy(c => c.CriadaEm)
            .Select(c => new ChaveIaResumo(c.Id, c.Dev, c.CriadaEm, c.UsadaEm, c.Revogada)).ToListAsync(ct);
    }

    public async Task Revogar(Guid id, CancellationToken ct)
    {
        SoLideranca();
        var c = await db.ChavesIa.FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw new NaoEncontradoException("Chave não encontrada.");
        c.Revogada = true;
        await db.SaveChangesAsync(ct);
    }

    /// <summary>Confere a chave em tempo constante. Sem filtro de empresa: é ela que diz de qual empresa a sessão é.</summary>
    public async Task<ChaveIa?> Autenticar(Guid id, string segredo, CancellationToken ct)
    {
        var c = await db.ChavesIa.IgnoreQueryFilters().AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct);
        if (c is null || c.Revogada || !segredo.StartsWith(PrefixoChave, StringComparison.Ordinal))
            return null;
        var ok = CryptographicOperations.FixedTimeEquals(Convert.FromHexString(c.SegredoHash), SHA256.HashData(Encoding.UTF8.GetBytes(segredo)));
        return ok ? c : null;
    }

    /// <summary>Grava ou atualiza (sessão retomada manda de novo, com tudo) a sessão que a máquina do dev mandou.</summary>
    public async Task<SessaoIa> Receber(Guid chaveId, SessaoRecebida s, CancellationToken ct)
    {
        var chave = await db.ChavesIa.FirstOrDefaultAsync(c => c.Id == chaveId && !c.Revogada, ct)
            ?? throw new SemPermissaoException("Chave revogada.");
        var ferramenta = (s.Ferramenta ?? "").Trim().ToLowerInvariant();
        if (!CalculoIa.Ferramentas.Contains(ferramenta))
            throw new RegraVioladaException($"Ferramenta desconhecida. Use: {string.Join(", ", CalculoIa.Ferramentas)}.");
        if (string.IsNullOrWhiteSpace(s.SessaoId) || s.SessaoId.Length > 100)
            throw new RegraVioladaException("Sessão sem identificador.");
        if (s.Fim < s.Inicio || s.Fim - s.Inicio > TimeSpan.FromDays(30) || s.MinutosAtivos is < 0 or > 60 * 24 * 30)
            throw new RegraVioladaException("Início e fim da sessão não batem.");
        int[] contagens = [s.Prompts, s.PromptsCurtos, s.PromptsSemContexto, s.Correcoes, s.Interrupcoes, s.UsosDeFerramenta, s.Subagentes, s.Skills, s.Compactacoes];
        if (contagens.Any(c => c is < 0 or > 1_000_000) || s.Modelos is { Count: > 20 } || s.CustoUsd is < 0 or > 100_000)
            throw new RegraVioladaException("Valores fora do esperado.");

        var agora = relogio.GetUtcNow();
        var hoje = await db.SessoesIa.CountAsync(x => x.ChaveId == chaveId && x.RecebidaEm > agora.AddDays(-1), ct);
        if (hoje >= MaxSessoesPorDia)
            throw new RegraVioladaException("Sessões demais em 24 horas para esta chave.");

        var modelos = (s.Modelos ?? []).Where(m => !string.IsNullOrWhiteSpace(m.Modelo) && m.Modelo.Length <= 100
            && new[] { m.Entrada, m.Saida, m.CacheEscrita5m, m.CacheEscrita1h, m.CacheLeitura }.All(v => v is >= 0 and < 100_000_000_000)).ToList();
        var custo = modelos.Count > 0 ? modelos.Sum(m => CalculoIa.Custo(m, o)) : s.CustoUsd ?? 0m;
        var tarefa = CalculoEntregas.LerBranch(s.Branch, oe.Tipos);

        var x = await db.SessoesIa.FirstOrDefaultAsync(v => v.Ferramenta == ferramenta && v.SessaoId == s.SessaoId && v.ChaveId == chaveId, ct);
        if (x is null)
        {
            x = new SessaoIa { ChaveId = chaveId, Ferramenta = ferramenta, SessaoId = s.SessaoId };
            db.SessoesIa.Add(x);
        }
        x.Dev = chave.Dev;
        x.Repositorio = CalculoIa.NormalizarRepo(s.Repositorio);
        x.Branch = s.Branch is { Length: <= 200 } b ? b : null;
        x.Tarefa = tarefa?.Tarefa;
        x.Modelo = modelos.OrderByDescending(m => m.Saida).Select(m => m.Modelo).FirstOrDefault();
        x.Modelos = string.Join(',', modelos.Select(m => m.Modelo).Distinct());
        x.Inicio = s.Inicio;
        x.Fim = s.Fim;
        x.MinutosAtivos = Math.Round(s.MinutosAtivos, 1);
        x.TokensEntrada = modelos.Sum(m => m.Entrada);
        x.TokensSaida = modelos.Sum(m => m.Saida);
        x.TokensCacheEscrita = modelos.Sum(m => m.CacheEscrita5m + m.CacheEscrita1h);
        x.TokensCacheLeitura = modelos.Sum(m => m.CacheLeitura);
        x.CustoUsd = Math.Round(custo, 4);
        x.Prompts = s.Prompts;
        x.PromptsCurtos = Math.Min(s.PromptsCurtos, s.Prompts);
        x.PromptsSemContexto = Math.Min(s.PromptsSemContexto, s.Prompts);
        x.Correcoes = s.Correcoes;
        x.Interrupcoes = s.Interrupcoes;
        x.UsosDeFerramenta = s.UsosDeFerramenta;
        x.Subagentes = s.Subagentes;
        x.Skills = s.Skills;
        x.UsouPlano = s.UsouPlano;
        x.Compactacoes = s.Compactacoes;
        x.NotaPrompt = CalculoIa.NotaPrompt(s.Prompts, x.PromptsCurtos, x.PromptsSemContexto, s.Correcoes, s.Interrupcoes);
        x.RecebidaEm = agora;
        chave.UsadaEm = agora;
        await db.SaveChangesAsync(ct);
        return x;
    }

    /// <summary>Governança do último inventário de cada agente: quais arquivos orientam a IA em cada repositório.</summary>
    async Task<Dictionary<string, List<string>>> GovernancaConhecida(CancellationToken ct)
    {
        var ultimas = (await db.Descobertas.Select(d => new { d.AgenteId, d.RecebidaEm, d.Inventario }).ToListAsync(ct))
            .GroupBy(d => d.AgenteId).Select(g => g.MaxBy(d => d.RecebidaEm)!.Inventario);
        var r = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        foreach (var json in ultimas)
        {
            Inventario? inv;
            try { inv = JsonSerializer.Deserialize<Inventario>(json, ServicoAgentes.Json); }
            catch (JsonException) { continue; }
            foreach (var repo in inv?.ContasGit.SelectMany(c => c.Repos).Where(x => !x.Arquivado) ?? [])
                r[repo.Nome] = repo.Governanca;
        }
        return r;
    }

    public async Task<ResumoIa> Resumo(int dias, CancellationToken ct)
    {
        dias = Math.Clamp(dias, 7, 365);
        var agora = relogio.GetUtcNow();
        var desde = agora.AddDays(-dias);
        var sessoes = await db.SessoesIa.Where(s => s.Fim >= desde).AsNoTracking().ToListAsync(ct);

        var ent = entregas is null ? null : await entregas.Resumo(null, dias, ct);
        var tarefasEsteira = (ent?.Tarefas ?? []).ToDictionary(t => (t.Repositorio.ToLowerInvariant(), t.Tarefa), t => t);

        var tarefas = sessoes.Where(s => s.Tarefa is not null)
            .GroupBy(s => (Repo: s.Repositorio?.ToLowerInvariant() ?? "", s.Tarefa!))
            .Select(g =>
            {
                tarefasEsteira.TryGetValue(g.Key, out var t);
                return new TarefaIa(g.First().Repositorio, g.Key.Item2, t?.Dev ?? g.First().Dev, g.Count(),
                    Math.Round(g.Sum(s => s.MinutosAtivos) / 60, 1), g.Sum(s => s.CustoUsd),
                    CalculoIa.Media(g.Select(s => (s.NotaPrompt, s.Prompts))), g.Sum(s => s.Correcoes),
                    t?.Voltas.Total ?? 0, t?.Situacao, t?.PrecisaAjuda ?? false);
            })
            .OrderByDescending(t => t.CustoUsd).ToList();

        var devs = sessoes.GroupBy(s => s.Dev, StringComparer.OrdinalIgnoreCase).Select(g =>
        {
            var l = g.ToList();
            var custo = l.Sum(s => s.CustoUsd);
            var tarefasDoDev = l.Where(s => s.Tarefa is not null).Select(s => (s.Repositorio?.ToLowerInvariant() ?? "", s.Tarefa!)).Distinct().ToList();
            return new DevIa(g.Key, l.Count, tarefasDoDev.Count, Math.Round(l.Sum(s => s.MinutosAtivos) / 60, 1), custo,
                Math.Round(custo * 30 / dias, 2), CalculoIa.Media(l.Select(s => (s.NotaPrompt, s.Prompts))),
                Math.Round((double)l.Sum(s => s.Correcoes) / l.Count, 1), l.Sum(s => s.Subagentes), l.Sum(s => s.Skills),
                l.Count(s => s.UsouPlano), CalculoIa.CachePct(l),
                tarefasDoDev.Count(k => tarefasEsteira.TryGetValue(k, out var t) && t.Voltas.Total > 0));
        }).OrderByDescending(d => d.CustoUsd).ToList();

        var modelos = sessoes.GroupBy(s => s.Modelo ?? s.Ferramenta)
            .Select(g => new ModeloIa(g.Key, g.Count(), g.Sum(s => s.CustoUsd))).OrderByDescending(m => m.CustoUsd).ToList();

        var conhecida = await GovernancaConhecida(ct);
        var sessoesPorRepo = sessoes.Where(s => s.Repositorio is not null)
            .GroupBy(s => s.Repositorio!, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.Count(), StringComparer.OrdinalIgnoreCase);
        var governanca = conhecida.Keys.Union(sessoesPorRepo.Keys, StringComparer.OrdinalIgnoreCase)
            .Select(repo => CalculoIa.Governanca(repo, conhecida.GetValueOrDefault(repo) ?? [], sessoesPorRepo.GetValueOrDefault(repo)))
            // Repositório que o agente não leu: sem dado de governança, não dá para afirmar que falta.
            .Where(g => conhecida.ContainsKey(g.Repositorio) || g.Sessoes > 0)
            .OrderByDescending(g => g.Sessoes).ThenBy(g => g.Repositorio).ToList();
        var governancaComDado = governanca.Where(g => conhecida.ContainsKey(g.Repositorio)).ToList();

        var custosTarefa = tarefas.Select(t => t.CustoUsd).Order().ToList();
        var totais = new TotaisIa(
            sessoes.Count, devs.Count, sessoes.Sum(s => s.CustoUsd), Math.Round(sessoes.Sum(s => s.MinutosAtivos) / 60, 1),
            CalculoIa.Media(sessoes.Select(s => (s.NotaPrompt, s.Prompts))), CalculoIa.CachePct(sessoes),
            custosTarefa.Count == 0 ? null : custosTarefa[custosTarefa.Count / 2], tarefas.Count, sessoes.Count(s => s.Tarefa is null));

        var devsEsteira = (ent?.Devs ?? []).Select(d => d.Dev).ToList();
        var recomendacoes = CalculoIa.Recomendar(sessoes, tarefas, devs, governancaComDado, devsEsteira, o, oe.AvisarEm);
        return new ResumoIa(desde, dias, totais, recomendacoes, tarefas.Take(100).ToList(), devs, modelos, governanca, o.Cobranca, o.PlanoMensalUsdPorDev);
    }
}
