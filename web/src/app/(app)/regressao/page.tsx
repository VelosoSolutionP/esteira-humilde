"use client";

import { Selo, Tabela, Titulo, useDados } from "@/components/ui";

type Item = { id: string; titulo: string; status: string; historia: string };

export default function Regressao() {
  const { dados } = useDados<Item[]>("regressao");
  return (
    <>
      <Titulo sub="Teste aprovado entra aqui e passa a ser cobrado a cada mudança. A bateria cresce a cada história.">
        Regressão {dados && <span className="text-laranja">({dados.length})</span>}
      </Titulo>
      <Tabela cabecalho={["HU", "Caso", "Situação"]} vazio={dados?.length === 0}>
        {dados?.map((c) => (
          <tr key={c.id}>
            <td className="px-3 py-2 font-mono text-xs text-laranja">{c.historia}</td>
            <td className="px-3 py-2">{c.titulo}</td>
            <td className="px-3 py-2"><Selo valor={c.status} /></td>
          </tr>
        ))}
      </Tabela>
    </>
  );
}
