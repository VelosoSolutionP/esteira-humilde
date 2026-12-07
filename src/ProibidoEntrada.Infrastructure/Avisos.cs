using System.Net;
using System.Net.Http.Json;
using System.Net.Mail;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using ProibidoEntrada.Application;
using ProibidoEntrada.Domain;

namespace ProibidoEntrada.Infrastructure;

/// <summary>Canais do aviso ao tech lead e ao gestor. Nada configurado: o aviso fica só no painel.</summary>
public sealed class OpcoesAvisos
{
    /// <summary>Webhook de entrada do Teams ou do Slack (recebe {"text": ...}).</summary>
    public string? Webhook { get; set; }
    public OpcoesSmtp Smtp { get; set; } = new();
    /// <summary>Endereços extras; os usuários com papel TechLead e Gestor da empresa já recebem.</summary>
    public string[] Emails { get; set; } = [];
}

public sealed class OpcoesSmtp
{
    public string? Host { get; set; }
    public int Porta { get; set; } = 587;
    public string? Usuario { get; set; }
    public string? Senha { get; set; }
    public string? De { get; set; }
}

public sealed class Avisos(HttpClient http, OpcoesAvisos o, IAppDb db, ILogger<Avisos> log) : IAvisos
{
    public async Task TarefaPrecisaDeAjuda(string repositorio, string tarefa, string? dev, Voltas v, CancellationToken ct)
    {
        var titulo = $"Tarefa {tarefa} precisa de ajuda ({dev ?? "dev não identificado"})";
        var texto = string.Join('\n',
            $"A tarefa {tarefa} de {repositorio} voltou {v.Total} vezes. Quem está nela pode precisar de ajuda.",
            "",
            $"Reabriu: {v.Reabriu} · Esteira barrou: {v.EsteiraBarrou} · Hotfix em produção: {v.Hotfix} · QA reprovou: {v.QaReprovou}",
            "",
            "Não é punição: é sinal para alguém sentar junto, rever o escopo ou pedir apoio. Detalhes no painel, em Entregas.");

        if (!string.IsNullOrWhiteSpace(o.Webhook))
        {
            try
            {
                using var r = await http.PostAsJsonAsync(o.Webhook, new { text = $"{titulo}\n\n{texto}" }, ct);
                r.EnsureSuccessStatusCode();
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
            {
                log.LogWarning(ex, "Aviso por webhook falhou para a tarefa {Tarefa}", tarefa);
            }
        }

        if (string.IsNullOrWhiteSpace(o.Smtp.Host))
            return;
        var para = (await db.Usuarios.Where(u => u.Ativo && (u.Papel == Papel.TechLead || u.Papel == Papel.Gestor))
                .Select(u => u.Email).ToListAsync(ct))
            .Concat(o.Emails).Where(e => e.Contains('@')).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (para.Count == 0)
            return;
        try
        {
            using var smtp = new SmtpClient(o.Smtp.Host, o.Smtp.Porta) { EnableSsl = true };
            if (!string.IsNullOrEmpty(o.Smtp.Usuario))
                smtp.Credentials = new NetworkCredential(o.Smtp.Usuario, o.Smtp.Senha);
            using var m = new MailMessage { From = new MailAddress(o.Smtp.De ?? o.Smtp.Usuario!), Subject = titulo, Body = texto };
            foreach (var e in para) m.To.Add(e);
            await smtp.SendMailAsync(m, ct);
        }
        catch (Exception ex) when (ex is SmtpException or FormatException or InvalidOperationException)
        {
            log.LogWarning(ex, "Aviso por e-mail falhou para a tarefa {Tarefa}", tarefa);
        }
    }
}
