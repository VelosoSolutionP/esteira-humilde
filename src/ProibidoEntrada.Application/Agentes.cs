using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using ProibidoEntrada.Contratos;
using ProibidoEntrada.Domain;

namespace ProibidoEntrada.Application;

public sealed record MatriculaCriada(Guid Id, string Token, DateTimeOffset ExpiraEm);

/// <summary>Instalação do agente (convite de uso único) e recebimento do que ele descobre.</summary>
public sealed class ServicoAgentes(IAppDb db, IUsuarioAtual usuario, ITrava trava, TimeProvider relogio, ServicoEntregas? entregas = null)
{
    public const string PrefixoMatricula = "pe_mat_";
    public const string PrefixoSegredo = "pe_ag_";
    public static readonly TimeSpan ValidadeMatricula = TimeSpan.FromHours(24);

    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() },
    };

    public async Task<MatriculaCriada> CriarMatricula(string nome, CancellationToken ct)
    {
        if (usuario.Papel != Papel.Dono)
            throw new SemPermissaoException("Só o Dono instala agente.");
        nome = nome.Trim();
        if (nome.Length is 0 or > 120)
            throw new RegraVioladaException("Dê um nome ao agente (até 120 caracteres), por exemplo o nome do servidor.");

        var token = PrefixoMatricula + Aleatorio();
        var agora = relogio.GetUtcNow();
        var m = new Matricula
        {
            TokenHash = Sha256(token),
            Nome = nome,
            CriadaPor = usuario.Id ?? Guid.Empty,
            CriadaEm = agora,
            ExpiraEm = agora + ValidadeMatricula,
        };
        db.Matriculas.Add(m);
        await db.SaveChangesAsync(ct);
        return new MatriculaCriada(m.Id, token, m.ExpiraEm);
    }

    /// <summary>
    /// Chamado pelo agente, sem login: o convite é a credencial. Vale uma vez, por 24 horas,
    /// e troca por um segredo do próprio agente (que só ele guarda).
    /// </summary>
    public async Task<RespostaMatricula> Matricular(PedidoMatricula p, CancellationToken ct)
    {
        var invalido = new SemPermissaoException("Convite inválido, vencido ou já usado. Gere outro no painel.");
        if (string.IsNullOrEmpty(p.Token) || !p.Token.StartsWith(PrefixoMatricula, StringComparison.Ordinal) || p.Token.Length > 100)
            throw invalido;

        var hash = Sha256(p.Token);
        var m = await db.Matriculas.IgnoreQueryFilters().FirstOrDefaultAsync(x => x.TokenHash == hash, ct) ?? throw invalido;
        await using var travado = await trava.TentarAsync($"matricula:{m.Id}", TimeSpan.FromSeconds(30)) ?? throw invalido;
        await db.Matriculas.Entry(m).ReloadAsync(ct);

        var agora = relogio.GetUtcNow();
        if (m.UsadaEm is not null || m.ExpiraEm < agora)
            throw invalido;

        var segredo = PrefixoSegredo + Aleatorio();
        var a = new Agente
        {
            TenantCnpj = m.TenantCnpj,
            Nome = m.Nome,
            Host = Cortar(p.Host, 200),
            Versao = Cortar(p.Versao, 40),
            SegredoHash = Sha256(segredo),
            CriadoEm = agora,
            DescobrirAgora = true,
        };
        db.Agentes.Add(a);
        m.UsadaEm = agora;
        m.AgenteId = a.Id;
        await db.SaveChangesAsync(ct);
        return new RespostaMatricula(a.Id, segredo);
    }

    /// <summary>Confere a credencial do agente em tempo constante. Devolve o agente ou null.</summary>
    public async Task<Agente?> Autenticar(Guid id, string segredo, CancellationToken ct)
    {
        var a = await db.Agentes.IgnoreQueryFilters().AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct);
        if (a is null || a.Revogado || !segredo.StartsWith(PrefixoSegredo, StringComparison.Ordinal))
            return null;
        var esperado = Convert.FromHexString(a.SegredoHash);
        var recebido = SHA256.HashData(Encoding.UTF8.GetBytes(segredo));
        return CryptographicOperations.FixedTimeEquals(esperado, recebido) ? a : null;
    }

    public async Task<Descoberta> ReceberInventario(Guid agenteId, Inventario inv, CancellationToken ct)
    {
        if (inv.Formato != 1)
            throw new RegraVioladaException($"Formato de inventário {inv.Formato} desconhecido. Atualize o painel.");
        if (inv.Containers.Count > 2000 || inv.Repositorios.Count > 500 || inv.Repositorios.Sum(r => r.Achados.Count) > 50_000
            || inv.ContasGit.Sum(c => c.Repos.Sum(r => r.Auditoria.Count)) > ServicoEntregas.MaxLinhasPorInventario)
            throw new RegraVioladaException("Inventário grande demais.");

        var agente = await db.Agentes.FirstOrDefaultAsync(a => a.Id == agenteId, ct)
            ?? throw new NaoEncontradoException("Agente não encontrado.");
        var agora = relogio.GetUtcNow();
        var resultado = Diagnostico.Avaliar(inv, agora);

        var anterior = await db.Descobertas
            .Where(d => d.AgenteId == agenteId)
            .OrderByDescending(d => d.RecebidaEm)
            .Select(d => d.Id)
            .FirstOrDefaultAsync(ct);
        var antes = anterior == Guid.Empty
            ? null
            : (await db.Riscos.Where(r => r.DescobertaId == anterior).Select(r => r.ImpressaoDigital).ToListAsync(ct)).ToHashSet();

        // O registro da esteira vai para EventosEntrega (cada linha uma vez); repetir em toda descoberta só enche o banco.
        var guardado = inv with
        {
            ContasGit = inv.ContasGit.Select(c => c with { Repos = c.Repos.Select(r => r with { Auditoria = [] }).ToList() }).ToList(),
        };
        var json = JsonSerializer.Serialize(guardado, Json);
        var d = new Descoberta
        {
            AgenteId = agenteId,
            RecebidaEm = agora,
            ColetadaEm = inv.ColetadoEm == default ? agora : inv.ColetadoEm,
            Inventario = json,
            HashInventario = Sha256(json),
            Avisos = JsonSerializer.Serialize(resultado.Avisos.Take(200).Select(a => Cortar(a, 500)), Json),
            Nota = resultado.Nota,
        };
        foreach (var r in resultado.Riscos)
        {
            var risco = new Risco
            {
                DescobertaId = d.Id,
                Codigo = Cortar(r.Codigo, 40),
                Categoria = r.Categoria,
                Severidade = r.Severidade,
                Ativo = Cortar(r.Ativo, 300),
                Detalhe = Cortar(r.Detalhe, 2000),
                Arquivo = r.Arquivo is null ? null : Cortar(r.Arquivo, 1000),
                Linha = r.Linha,
                Trecho = r.Trecho is null ? null : Cortar(r.Trecho, 500),
                ImpressaoDigital = r.ImpressaoDigital,
                Novo = antes is not null && !antes.Contains(r.ImpressaoDigital),
            };
            db.Riscos.Add(risco);
            if (!d.Riscos.Contains(risco))
                d.Riscos.Add(risco);
        }
        d.Criticos = d.Riscos.Count(r => r.Severidade == Severidade.Critica);
        d.Altos = d.Riscos.Count(r => r.Severidade == Severidade.Alta);
        d.Medios = d.Riscos.Count(r => r.Severidade == Severidade.Media);
        d.Baixos = d.Riscos.Count(r => r.Severidade == Severidade.Baixa);
        d.Novos = d.Riscos.Count(r => r.Novo);
        d.Resolvidos = antes is null ? 0 : antes.Except(d.Riscos.Select(r => r.ImpressaoDigital)).Count();

        db.Descobertas.Add(d);
        if (entregas is not null)
            await entregas.Importar(inv.ContasGit.Where(c => c.Conectou)
                .SelectMany(c => c.Repos.Select(r => (r.Nome, (IReadOnlyList<string>)r.Auditoria))), ct);
        agente.UltimaDescoberta = agora;
        agente.DescobrirAgora = false;
        if (!string.IsNullOrEmpty(inv.VersaoAgente) && agente.Versao != inv.VersaoAgente)
            agente.Versao = Cortar(inv.VersaoAgente, 40);
        await db.SaveChangesAsync(ct);
        return d;
    }

    public static string Sha256(string s) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(s)));

    static string Aleatorio() => Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))
        .TrimEnd('=').Replace('+', '-').Replace('/', '_');

    static string Cortar(string? s, int max) => s is null ? "" : s.Length <= max ? s : s[..(max - 1)] + "…";
}
