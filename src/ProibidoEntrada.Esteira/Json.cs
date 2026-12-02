using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace ProibidoEntrada.Esteira;

/// <summary>Resposta em JSON, igual na linha de comando e na biblioteca nativa. Sem reflexão (compila nativo).</summary>
public static class Json
{
    static readonly JsonWriterOptions Opcoes = new() { Indented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    public static string ParaJson(this ResultadoPromocao r)
    {
        using var ms = new MemoryStream();
        using (var w = new Utf8JsonWriter(ms, Opcoes))
        {
            w.WriteStartObject();
            w.WriteBoolean("aprovado", r.Aprovado);
            w.WriteString("veredito", r.Veredito.ToString());
            w.WriteString("titulo", r.Titulo);
            w.WriteString("mensagem", r.Mensagem);
            if (r.Correcao is not null)
                w.WriteString("correcao", r.Correcao);
            w.WriteStartArray("commits");
            foreach (var c in r.Commits ?? [])
                w.WriteStringValue(c);
            w.WriteEndArray();
            w.WriteEndObject();
        }
        return Encoding.UTF8.GetString(ms.ToArray());
    }
}
