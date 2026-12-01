"use client";

import Link from "next/link";
import { useState } from "react";
import { Aviso, Botao, Selo, Tabela, Titulo, dataHora, nome, useAcao, useDados } from "@/components/ui";
import { BotoesDefeito, type Defeito } from "@/components/defeito";

const FILTROS = ["", "Rascunho", "Aberto", "CorrigidoPeloDev", "Fechado", "Descartado"];

export default function Defeitos() {
  const [status, setStatus] = useState("");
  const { dados, recarregar } = useDados<Defeito[]>(`defeitos${status ? `?status=${status}` : ""}`);
  const acao = useAcao(recarregar);
  return (
    <>
      <Titulo sub="Rascunho só vira Defeito com o clique do QA. Defeito só fecha com reteste CORRIGIDO em 3 de 3.">Defeitos</Titulo>
      <Aviso erro={acao.erro} aviso={acao.aviso} />
      <div className="mb-3 flex flex-wrap gap-2">
        {FILTROS.map((f) => (
          <Botao key={f} variante={status === f ? "secundario" : "fantasma"} onClick={() => setStatus(f)}>{f ? nome(f) : "Todos"}</Botao>
        ))}
      </div>
      <Tabela cabecalho={["Defeito", "HU", "Status", "Sev.", "Origem", "Criado", ""]} vazio={dados?.length === 0}>
        {dados?.map((d) => (
          <tr key={d.id}>
            <td className="px-3 py-2">{d.titulo}</td>
            <td className="px-3 py-2 font-mono text-xs"><Link className="text-laranja hover:underline" href={`/historias/${d.historiaId}`}>{d.historia}</Link></td>
            <td className="px-3 py-2"><Selo valor={d.status} /></td>
            <td className="px-3 py-2"><Selo valor={d.severidade} /></td>
            <td className="px-3 py-2 text-xs text-apagado">{d.daExploracao ? "exploração" : "triagem 3 de 3"}</td>
            <td className="px-3 py-2 text-apagado">{dataHora(d.criadoEm)}</td>
            <td className="px-3 py-2 text-right"><BotoesDefeito d={d} acao={acao} /></td>
          </tr>
        ))}
      </Tabela>
    </>
  );
}
