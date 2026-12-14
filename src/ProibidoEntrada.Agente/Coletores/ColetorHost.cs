using System.Globalization;
using System.Net;
using ProibidoEntrada.Contratos;

namespace ProibidoEntrada.Agente.Coletores;

/// <summary>
/// O servidor, lido pelo /etc e /proc montados em somente leitura. Sem root, sem executar nada no host.
/// O /proc/1/net mostra as portas do servidor (rede do processo 1), sem precisar de network_mode: host.
/// </summary>
public sealed class ColetorHost(OpcoesAgente o)
{
    static readonly string[] SinaisDeBackup =
        ["backup", "restic", "borg", "pgbackrest", "barman", "wal-g", "pg_dump", "pg_basebackup", "mysqldump", "mongodump", "rsnapshot", "duplicity", "kopia"];

    string H(string rel) => Path.Combine(o.RaizHost, rel);

    public InfoHost Coletar(List<string> avisos)
    {
        return new InfoHost
        {
            Nome = Ler("etc/hostname")?.Trim() ?? Environment.MachineName,
            Sistema = OsRelease(),
            Kernel = LerAbs("/proc/sys/kernel/osrelease")?.Trim(),
            HorasLigado = double.TryParse(Ler("proc/uptime")?.Split(' ')[0], CultureInfo.InvariantCulture, out var s) ? Math.Round(s / 3600, 1) : null,
            Portas = Portas(avisos),
            Ssh = Ssh(avisos),
            Firewall = Firewall(),
            AtualizacaoAutomatica = Atualizacao(),
            Discos = Discos(),
            AgendamentosBackup = Agendamentos(avisos),
        };
    }

    /// <summary>
    /// No Ubuntu o /etc/os-release é um atalho para /usr/lib/os-release, que não está montado.
    /// Por isso tenta também o /etc/lsb-release, que é arquivo de verdade.
    /// </summary>
    string? OsRelease()
    {
        foreach (var (arquivo, chave) in new[] { ("etc/os-release", "PRETTY_NAME="), ("etc/lsb-release", "DISTRIB_DESCRIPTION="), ("etc/redhat-release", "") })
        {
            var t = Ler(arquivo);
            if (t is null)
                continue;
            var l = chave.Length == 0 ? t.Split('\n')[0] : t.Split('\n').FirstOrDefault(x => x.StartsWith(chave, StringComparison.Ordinal))?[chave.Length..];
            if (!string.IsNullOrWhiteSpace(l))
                return l.Trim().Trim('"');
        }
        return null;
    }

    // ---------- Portas ----------

    List<PortaAberta> Portas(List<string> avisos)
    {
        var lista = new List<PortaAberta>();
        foreach (var (arq, v6) in new[] { ("proc/1/net/tcp", false), ("proc/1/net/tcp6", true) })
        {
            var t = Ler(arq);
            if (t is null)
            {
                avisos.Add($"Não consegui ler {arq}: portas abertas do servidor ficaram de fora.");
                continue;
            }
            lista.AddRange(LerTabelaTcp(t, v6));
        }
        return lista.DistinctBy(p => (p.Endereco, p.Porta)).OrderBy(p => p.Porta).ToList();
    }

    /// <summary>Formato do /proc/net/tcp: endereço local em hexadecimal; estado 0A = LISTEN.</summary>
    public static IEnumerable<PortaAberta> LerTabelaTcp(string texto, bool v6)
    {
        foreach (var linha in texto.ReplaceLineEndings("\n").Split('\n').Skip(1))
        {
            var c = linha.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (c.Length < 4 || c[3] != "0A")
                continue;
            var partes = c[1].Split(':');
            if (partes.Length != 2)
                continue;
            var porta = int.Parse(partes[1], NumberStyles.HexNumber);
            var ip = Ip(partes[0], v6);
            if (ip is null)
                continue;
            var local = IPAddress.IsLoopback(ip) || (ip.IsIPv4MappedToIPv6 && IPAddress.IsLoopback(ip.MapToIPv4()));
            yield return new PortaAberta("tcp", ip.ToString(), porta, local);
        }
    }

    static IPAddress? Ip(string hex, bool v6)
    {
        try
        {
            var bytes = Convert.FromHexString(hex);
            // O kernel escreve cada palavra de 32 bits na ordem da máquina (little-endian).
            for (var i = 0; i < bytes.Length; i += 4)
                Array.Reverse(bytes, i, 4);
            return v6 == (bytes.Length == 16) ? new IPAddress(bytes) : null;
        }
        catch (FormatException) { return null; }
    }

    // ---------- SSH ----------

    InfoSsh? Ssh(List<string> avisos)
    {
        var principal = H("etc/ssh/sshd_config");
        if (!File.Exists(principal))
            return null;
        var valores = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            LerSshd(principal, valores, 0);
        }
        catch (UnauthorizedAccessException)
        {
            avisos.Add("Não tive permissão para ler o sshd_config.");
            return new InfoSsh { Lido = false };
        }
        return new InfoSsh
        {
            Lido = true,
            PermitRootLogin = valores.GetValueOrDefault("PermitRootLogin"),
            PasswordAuthentication = valores.GetValueOrDefault("PasswordAuthentication"),
            KbdInteractiveAuthentication = valores.GetValueOrDefault("KbdInteractiveAuthentication"),
            Porta = int.TryParse(valores.GetValueOrDefault("Port"), out var p) ? p : null,
            MaxAuthTries = int.TryParse(valores.GetValueOrDefault("MaxAuthTries"), out var m) ? m : null,
        };
    }

    /// <summary>Como o OpenSSH: vale o primeiro valor encontrado, e Include entra no lugar onde aparece. Para no primeiro Match.</summary>
    void LerSshd(string arquivo, Dictionary<string, string> valores, int profundidade)
    {
        if (profundidade > 3)
            return;
        foreach (var bruto in File.ReadLines(arquivo))
        {
            var l = bruto.Trim();
            if (l.Length == 0 || l.StartsWith('#'))
                continue;
            var partes = l.Split((char[])[' ', '\t', '='], 2, StringSplitOptions.RemoveEmptyEntries);
            if (partes.Length < 2)
                continue;
            var (chave, valor) = (partes[0], partes[1].Trim());
            if (chave.Equals("Match", StringComparison.OrdinalIgnoreCase))
                return;
            if (chave.Equals("Include", StringComparison.OrdinalIgnoreCase))
            {
                foreach (var padrao in valor.Split(' ', StringSplitOptions.RemoveEmptyEntries))
                {
                    var abs = padrao.StartsWith('/') ? H(padrao.TrimStart('/')) : H("etc/ssh/" + padrao);
                    var dir = Path.GetDirectoryName(abs)!;
                    if (!Directory.Exists(dir))
                        continue;
                    foreach (var f in Directory.GetFiles(dir, Path.GetFileName(abs)).Order(StringComparer.Ordinal))
                    {
                        try { LerSshd(f, valores, profundidade + 1); }
                        catch (UnauthorizedAccessException) { }
                    }
                }
                continue;
            }
            valores.TryAdd(chave, valor);
        }
    }

    // ---------- Firewall, atualização, disco ----------

    InfoFirewall Firewall()
    {
        var ufw = Ler("etc/ufw/ufw.conf");
        if (ufw is not null)
            return new InfoFirewall { Ferramenta = "ufw", Ativo = ufw.Split('\n').Any(l => l.Trim().Equals("ENABLED=yes", StringComparison.OrdinalIgnoreCase)) };
        const string quer = "etc/systemd/system/multi-user.target.wants/";
        if (Directory.Exists(H("etc/firewalld")))
            return new InfoFirewall { Ferramenta = "firewalld", Ativo = File.Exists(H(quer + "firewalld.service")) };
        if (File.Exists(H("etc/nftables.conf")))
            return new InfoFirewall { Ferramenta = "nftables", Ativo = File.Exists(H(quer + "nftables.service")) };
        return new InfoFirewall();
    }

    bool? Atualizacao()
    {
        if (!Directory.Exists(H("etc/apt")))
            return null;
        var t = Ler("etc/apt/apt.conf.d/20auto-upgrades");
        return t is not null && t.Contains("Unattended-Upgrade \"1\"", StringComparison.Ordinal);
    }

    List<InfoDisco> Discos()
    {
        var lista = new List<InfoDisco>();
        try
        {
            // O /etc montado mora no disco raiz do servidor.
            var d = new DriveInfo(H("etc"));
            if (d.IsReady)
                lista.Add(new InfoDisco("/", d.TotalSize, d.AvailableFreeSpace));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException) { }
        return lista;
    }

    /// <summary>Procura agendamento de backup no cron e nos timers do systemd. Manda só o arquivo e a palavra encontrada.</summary>
    List<string> Agendamentos(List<string> avisos)
    {
        var achados = new List<string>();
        var arquivos = new List<string>();
        if (File.Exists(H("etc/crontab"))) arquivos.Add(H("etc/crontab"));
        foreach (var d in new[] { "etc/cron.d", "etc/cron.daily", "etc/cron.hourly", "etc/cron.weekly" })
            if (Directory.Exists(H(d))) arquivos.AddRange(Directory.GetFiles(H(d)));
        if (Directory.Exists(H("etc/systemd/system")))
            arquivos.AddRange(Directory.GetFiles(H("etc/systemd/system"), "*.timer"));

        foreach (var f in arquivos)
        {
            string texto;
            try { texto = Path.GetFileName(f) + "\n" + File.ReadAllText(f); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { continue; }
            var sinal = SinaisDeBackup.FirstOrDefault(s => texto.Contains(s, StringComparison.OrdinalIgnoreCase));
            if (sinal is not null)
                achados.Add($"{Path.GetRelativePath(o.RaizHost, f)}: {sinal}");
        }
        if (achados.Count == 0)
            avisos.Add("Crontab de cada usuário não é lido (fica em /var/spool, só o root lê). Se o backup está lá, a suspeita de 'sem backup' pode ser falsa.");
        return achados;
    }

    string? Ler(string rel) => LerAbs(H(rel));

    static string? LerAbs(string abs)
    {
        try { return File.Exists(abs) ? File.ReadAllText(abs) : null; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return null; }
    }
}
