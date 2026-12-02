package proibidoentrada;

/** java -cp jna.jar:classes proibidoentrada.Teste &lt;pasta-do-repo&gt; */
public final class Teste {
    public static void main(String[] a) {
        try (LibPE pe = new LibPE("")) {
            System.out.println("versão " + pe.versao());
            LibPE.Resultado r = pe.esteiraConferir("dev", "hml", "", a[0]);
            if (!r.aprovado() || !r.resposta().contains("\"Promocao\"")) throw new AssertionError(r);
            r = pe.esteiraConferir("feat/x", "main", "", a[0]);
            if (r.aprovado() || !r.resposta().contains("Pulando ambiente")) throw new AssertionError(r);
            System.out.println("barrado: " + r.resposta().lines().filter(l -> l.contains("titulo")).findFirst().orElse("").trim());
            try {
                pe.esteiraConferir("dev", "hml", "", "/nao/existe");
                throw new AssertionError("devia falhar");
            } catch (LibPE.ErroPE e) {
                if (e.codigo != -10) throw e;
                System.out.println("erro tratado: " + e.getMessage());
            }
        }
        System.out.println("java ok");
    }
}
