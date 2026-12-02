using System.Diagnostics;

namespace ProibidoEntrada.Esteira;

/// <summary>O que a regra precisa saber do histórico. Separado para testar sem depender de onde roda.</summary>
public interface IHistorico
{
    /// <summary>Commits com conteúdo que estão em <paramref name="ate"/> e faltam em <paramref name="de"/> (sem merge commits).</summary>
    IReadOnlyList<string> Faltando(string de, string ate);
    string MergeBase(string a, string b);
}

/// <summary>Lê o histórico chamando o git da máquina. Nada é alterado no repositório.</summary>
public sealed class HistoricoGit(string? pasta = null) : IHistorico
{
    public IReadOnlyList<string> Faltando(string de, string ate) =>
        Git("log", "--no-merges", "--format=%h %s", $"{de}..{ate}")
            .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    public string MergeBase(string a, string b) => Git("merge-base", a, b).Trim();

    string Git(params string[] args)
    {
        if (pasta is not null && !Directory.Exists(pasta))
            throw new ErroEsteira($"Pasta do repositório não encontrada: {pasta}");
        var psi = new ProcessStartInfo("git") { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
        if (pasta is not null)
            psi.WorkingDirectory = pasta;
        foreach (var a in args)
            psi.ArgumentList.Add(a);
        Process? p;
        try { p = Process.Start(psi); }
        catch (System.ComponentModel.Win32Exception) { throw new ErroEsteira("git não encontrado: instale o git e deixe no PATH."); }
        using var _ = p ?? throw new ErroEsteira("Não consegui executar o git.");
        var saida = p.StandardOutput.ReadToEnd();
        var erro = p.StandardError.ReadToEnd();
        p.WaitForExit();
        if (p.ExitCode != 0)
            throw new ErroEsteira($"git {string.Join(' ', args)}: {erro.Trim()}");
        return saida;
    }
}

public sealed class ErroEsteira(string mensagem) : Exception(mensagem);
