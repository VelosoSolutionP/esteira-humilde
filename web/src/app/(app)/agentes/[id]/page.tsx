"use client";

import Link from "next/link";
import { use } from "react";
import { Nota, Tabela, Titulo, dataHora, useDados } from "@/components/ui";

type Item = { id: string; recebidaEm: string; coletadaEm: string; nota: number; criticos: number; altos: number; medios: number; baixos: number; novos: number; resolvidos: number };
type Agente = { id: string; nome: string; host: string };

export default function HistoricoAgente({ params }: { params: Promise<{ id: string }> }) {
  const { id } = use(params);
  const { dados: lista } = useDados<Item[]>(`agentes/${id}/descobertas`);
  const { dados: agentes } = useDados<Agente[]>("agentes");
  const a = agentes?.find((x) => x.id === id);

  return (
    <>
      <Titulo sub={a ? `${a.host} · cada linha é uma descoberta e o diagnóstico dela` : undefined}>
        <Link href="/agentes" className="text-apagado hover:text-laranja">Agentes</Link> / {a?.nome ?? "…"}
      </Titulo>
      <Tabela cabecalho={["Quando", "Nota", "Crít.", "Altas", "Médias", "Baixas", "Novos", "Resolvidos"]} vazio={lista?.length === 0}>
        {lista?.map((d) => (
          <tr key={d.id}>
            <td className="px-3 py-2"><Link className="hover:text-laranja" href={`/descobertas/${d.id}`}>{dataHora(d.recebidaEm)}</Link></td>
            <td className="px-3 py-2 text-lg"><Nota valor={d.nota} /></td>
            <td className="px-3 py-2 tabular-nums text-critico">{d.criticos}</td>
            <td className="px-3 py-2 tabular-nums text-alto">{d.altos}</td>
            <td className="px-3 py-2 tabular-nums text-medio">{d.medios}</td>
            <td className="px-3 py-2 tabular-nums text-apagado">{d.baixos}</td>
            <td className="px-3 py-2 tabular-nums text-laranja">{d.novos ? `+${d.novos}` : "0"}</td>
            <td className="px-3 py-2 tabular-nums text-ok">{d.resolvidos ? `−${d.resolvidos}` : "0"}</td>
          </tr>
        ))}
      </Tabela>
    </>
  );
}
