package proibidoentrada;

import com.sun.jna.Library;
import com.sun.jna.Native;
import com.sun.jna.ptr.IntByReference;
import java.nio.charset.StandardCharsets;

/**
 * Wrapper Java da libpe (proibido-ENTRADA), com JNA (net.java.dev.jna:jna 5.x), como os exemplos Java do ACBrLib.
 * LGPL 2.1 ou posterior. Comunidade DevHumilde, sem custo.
 *
 * <pre>
 * try (LibPE pe = new LibPE("PE.ini")) {
 *     String json = pe.esteiraConferir("hotfix/x", "main", "", ".");
 * }
 * </pre>
 * A libpe é procurada pelo nome "pe" no jna.library.path (ou caminho completo em PE_LIB).
 */
public final class LibPE implements AutoCloseable {
    public static final int PE_OK = 0, PE_BARRADO = 1;

    /** Mapeamento direto das funções de include/pe.h. */
    public interface Nativa extends Library {
        int PE_Inicializar(String eArqConfig);
        int PE_Finalizar();
        int PE_Nome(byte[] sNome, IntByReference esTamanho);
        int PE_Versao(byte[] sVersao, IntByReference esTamanho);
        int PE_UltimoRetorno(byte[] sMensagem, IntByReference esTamanho);
        int PE_ConfigLerValor(String eSessao, String eChave, byte[] sValor, IntByReference esTamanho);
        int PE_ConfigGravarValor(String eSessao, String eChave, String eValor);
        int PE_ConfigGravar(String eArqConfig);
        int PE_EsteiraConferir(String eOrigem, String eDestino, String eSha, String ePastaRepo, byte[] sResposta, IntByReference esTamanho);
    }

    public static final class ErroPE extends RuntimeException {
        public final int codigo;
        ErroPE(int codigo, String mensagem) { super("libpe " + codigo + ": " + mensagem); this.codigo = codigo; }
    }

    /** Resultado de uma função de regra: código (0 aprovado, 1 barrado) e resposta (JSON). */
    public record Resultado(int codigo, String resposta) {
        public boolean aprovado() { return codigo == PE_OK; }
    }

    private interface ComBuffer { int chamar(byte[] buffer, IntByReference tamanho); }

    private final Nativa lib;
    private boolean aberta = true;

    public LibPE(String arqConfig) {
        String caminho = System.getenv("PE_LIB");
        lib = Native.load(caminho != null && !caminho.isEmpty() ? caminho : "pe", Nativa.class,
            java.util.Map.of(Library.OPTION_STRING_ENCODING, "UTF-8"));
        checar(lib.PE_Inicializar(arqConfig == null ? "" : arqConfig));
    }

    public String nome() { return texto(lib::PE_Nome).resposta(); }
    public String versao() { return texto(lib::PE_Versao).resposta(); }
    public String ultimoRetorno() { return texto(lib::PE_UltimoRetorno).resposta(); }

    public String configLer(String sessao, String chave) { return texto((b, t) -> lib.PE_ConfigLerValor(sessao, chave, b, t)).resposta(); }
    public void configGravarValor(String sessao, String chave, String valor) { checar(lib.PE_ConfigGravarValor(sessao, chave, valor)); }
    public void configGravar(String arqConfig) { checar(lib.PE_ConfigGravar(arqConfig == null ? "" : arqConfig)); }

    /** Barrado não é exceção: veja {@link Resultado#aprovado()}. A resposta é JSON. */
    public Resultado esteiraConferir(String origem, String destino, String sha, String pastaRepo) {
        return texto((b, t) -> lib.PE_EsteiraConferir(origem, destino, sha == null ? "" : sha, pastaRepo == null ? "" : pastaRepo, b, t));
    }

    @Override
    public void close() {
        if (aberta) { lib.PE_Finalizar(); aberta = false; }
    }

    private Resultado texto(ComBuffer f) {
        byte[] buf = new byte[1024];
        IntByReference t = new IntByReference(buf.length);
        int codigo = checar(f.chamar(buf, t));
        if (t.getValue() >= buf.length) { // cortou: a resposta inteira está no último retorno
            buf = new byte[t.getValue() + 1];
            t = new IntByReference(buf.length);
            lib.PE_UltimoRetorno(buf, t);
        }
        return new Resultado(codigo, new String(buf, 0, Math.min(t.getValue(), buf.length - 1), StandardCharsets.UTF_8));
    }

    private int checar(int codigo) {
        if (codigo < 0) {
            byte[] buf = new byte[4096];
            IntByReference t = new IntByReference(buf.length);
            lib.PE_UltimoRetorno(buf, t);
            throw new ErroPE(codigo, new String(buf, 0, Math.min(t.getValue(), buf.length - 1), StandardCharsets.UTF_8));
        }
        return codigo;
    }
}
