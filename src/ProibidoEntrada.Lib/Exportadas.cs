using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using ProibidoEntrada.Esteira;

namespace ProibidoEntrada.Lib;

/// <summary>
/// Funções exportadas da libpe, no costume ACBrLib:
/// <list type="bullet">
/// <item>texto de entrada e saída em UTF-8, terminado em zero;</item>
/// <item>respostas num buffer do chamador: <c>esTamanho</c> entra com o tamanho do buffer e sai com o tamanho da
/// resposta inteira. Se sair maior ou igual ao buffer, a resposta foi cortada: chame <c>PE_UltimoRetorno</c> com um
/// buffer desse tamanho + 1;</item>
/// <item>retorno: 0 ok/aprovado, 1 barrado pela regra, negativo = erro (mensagem em <c>PE_UltimoRetorno</c>).</item>
/// </list>
/// Uma instância por processo (como a versão ST do ACBrLib); as chamadas são serializadas.
/// </summary>
public static unsafe class Exportadas
{
    public const int Ok = 0, Barrado = 1, NaoInicializada = -1, ParametroInvalido = -2, Erro = -10;

    static readonly Lock trava = new();
    static Ini? config;
    static string? arquivoConfig;
    static string ultimo = "";

    [UnmanagedCallersOnly(EntryPoint = "PE_Inicializar", CallConvs = [typeof(CallConvCdecl)])]
    public static int Inicializar(byte* eArqConfig) => Proteger(() =>
    {
        arquivoConfig = Texto(eArqConfig) is { Length: > 0 } a ? a : null;
        config = Ini.LerArquivo(arquivoConfig);
        return Retornar(Ok, "Inicializada.");
    }, exigeInicio: false);

    [UnmanagedCallersOnly(EntryPoint = "PE_Finalizar", CallConvs = [typeof(CallConvCdecl)])]
    public static int Finalizar() => Proteger(() =>
    {
        config = null;
        arquivoConfig = null;
        return Retornar(Ok, "Finalizada.");
    }, exigeInicio: false);

    [UnmanagedCallersOnly(EntryPoint = "PE_Nome", CallConvs = [typeof(CallConvCdecl)])]
    public static int Nome(byte* sNome, int* esTamanho) => Proteger(() => Responder(Ok, "libpe proibido-ENTRADA", sNome, esTamanho), exigeInicio: false);

    [UnmanagedCallersOnly(EntryPoint = "PE_Versao", CallConvs = [typeof(CallConvCdecl)])]
    public static int Versao(byte* sVersao, int* esTamanho) => Proteger(() =>
        Responder(Ok, typeof(Promocao).Assembly.GetName().Version?.ToString(3) ?? "0.0.0", sVersao, esTamanho), exigeInicio: false);

    [UnmanagedCallersOnly(EntryPoint = "PE_UltimoRetorno", CallConvs = [typeof(CallConvCdecl)])]
    public static int UltimoRetorno(byte* sMensagem, int* esTamanho)
    {
        lock (trava)
            return Copiar(ultimo, sMensagem, esTamanho) ? Ok : ParametroInvalido;
    }

    [UnmanagedCallersOnly(EntryPoint = "PE_ConfigLerValor", CallConvs = [typeof(CallConvCdecl)])]
    public static int ConfigLerValor(byte* eSessao, byte* eChave, byte* sValor, int* esTamanho) => Proteger(() =>
        Responder(Ok, config![Obrigatorio(eSessao, "eSessao"), Obrigatorio(eChave, "eChave")] ?? "", sValor, esTamanho));

    [UnmanagedCallersOnly(EntryPoint = "PE_ConfigGravarValor", CallConvs = [typeof(CallConvCdecl)])]
    public static int ConfigGravarValor(byte* eSessao, byte* eChave, byte* eValor) => Proteger(() =>
    {
        config!.Gravar(Obrigatorio(eSessao, "eSessao"), Obrigatorio(eChave, "eChave"), Texto(eValor) ?? "");
        return Retornar(Ok, "Gravado.");
    });

    /// <summary>Grava a configuração no arquivo (o de PE_Inicializar, se eArqConfig vier vazio).</summary>
    [UnmanagedCallersOnly(EntryPoint = "PE_ConfigGravar", CallConvs = [typeof(CallConvCdecl)])]
    public static int ConfigGravar(byte* eArqConfig) => Proteger(() =>
    {
        var destino = Texto(eArqConfig) is { Length: > 0 } a ? a : arquivoConfig
            ?? throw new ArgumentException("Informe eArqConfig (a lib foi inicializada sem arquivo).");
        File.WriteAllText(destino, config!.ParaTexto());
        return Retornar(Ok, $"Gravado em {destino}.");
    });

    /// <summary>
    /// Confere a entrada de <c>eOrigem</c> em <c>eDestino</c>. <c>eSha</c> vazio = ponta da própria origem.
    /// <c>ePastaRepo</c> vazio = pasta atual. Ambientes e remoto vêm de [Esteira] Ambientes / Remoto.
    /// Resposta: JSON com aprovado, veredito, titulo, mensagem, correcao, commits.
    /// </summary>
    [UnmanagedCallersOnly(EntryPoint = "PE_EsteiraConferir", CallConvs = [typeof(CallConvCdecl)])]
    public static int EsteiraConferir(byte* eOrigem, byte* eDestino, byte* eSha, byte* ePastaRepo, byte* sResposta, int* esTamanho) => Proteger(() =>
    {
        var origem = Obrigatorio(eOrigem, "eOrigem");
        var pedido = new PedidoPromocao
        {
            Origem = origem,
            Destino = Obrigatorio(eDestino, "eDestino"),
            ShaOrigem = Texto(eSha) is { Length: > 0 } s ? s : origem,
            Ambientes = (config!["Esteira", "Ambientes"] ?? "dev,hml,main").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries),
            Remoto = config["Esteira", "Remoto"] ?? "origin",
        };
        var r = Promocao.Conferir(pedido, new HistoricoGit(Texto(ePastaRepo) is { Length: > 0 } p ? p : null));
        return Responder(r.Aprovado ? Ok : Barrado, r.ParaJson(), sResposta, esTamanho);
    });

    // ---------- apoio ----------

    static int Proteger(Func<int> f, bool exigeInicio = true)
    {
        lock (trava)
        {
            if (exigeInicio && config is null)
                return Retornar(NaoInicializada, "Biblioteca não inicializada: chame PE_Inicializar.");
            try { return f(); }
            catch (ArgumentException e) { return Retornar(ParametroInvalido, e.Message); }
            catch (Exception e) { return Retornar(Erro, e.Message); }
        }
    }

    static int Retornar(int codigo, string mensagem)
    {
        ultimo = mensagem;
        return codigo;
    }

    static int Responder(int codigo, string resposta, byte* buffer, int* esTamanho)
    {
        ultimo = resposta;
        return Copiar(resposta, buffer, esTamanho) ? codigo : Retornar(ParametroInvalido, "esTamanho nulo.");
    }

    /// <summary>Copia o que couber (com o zero final) e devolve em esTamanho o tamanho da resposta inteira, em bytes.</summary>
    static bool Copiar(string texto, byte* buffer, int* esTamanho)
    {
        if (esTamanho is null)
            return false;
        var bytes = Encoding.UTF8.GetBytes(texto);
        var cabe = *esTamanho;
        if (buffer is not null && cabe > 0)
        {
            var n = Math.Min(bytes.Length, cabe - 1);
            bytes.AsSpan(0, n).CopyTo(new Span<byte>(buffer, n));
            buffer[n] = 0;
        }
        *esTamanho = bytes.Length;
        return true;
    }

    static string? Texto(byte* p) => p is null ? null : Marshal.PtrToStringUTF8((nint)p);

    static string Obrigatorio(byte* p, [CallerArgumentExpression(nameof(p))] string nome = "") =>
        Texto(p) is { Length: > 0 } t ? t : throw new ArgumentException($"{nome} é obrigatório.");
}
