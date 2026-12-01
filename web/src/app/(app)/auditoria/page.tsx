"use client";

import { ShieldCheck, ShieldAlert } from "lucide-react";
import { Tabela, Titulo, dataHora, useDados } from "@/components/ui";

type Linha = { id: number; usuarioId: string | null; acao: string; entidade: string; entidadeId: string; dados: string; em: string; hash: string };
type Integridade = { integra: boolean; conferidas: number; quebraEm: number | null };

export default function Auditoria() {
  const { dados } = useDados<Linha[]>("auditoria");
  const { dados: integ } = useDados<Integridade>("auditoria/integridade");
  return (
    <>
      <Titulo sub="Cada gravação vira uma linha, encadeada por hash. O banco recusa alterar ou apagar.">Auditoria</Titulo>
      {integ && (
        <div className={`mb-4 flex items-center gap-2 rounded-lg border px-4 py-3 text-sm ${integ.integra ? "border-ok/50 bg-ok/10 text-ok" : "border-critico/50 bg-critico/10 text-critico"}`}>
          {integ.integra ? <ShieldCheck size={18} /> : <ShieldAlert size={18} />}
          {integ.integra ? `Cadeia íntegra: ${integ.conferidas} registros conferidos.` : `Cadeia quebrada no registro ${integ.quebraEm}.`}
        </div>
      )}
      <Tabela cabecalho={["#", "Quando", "Ação", "O quê", "Dados", "Hash"]} vazio={dados?.length === 0}>
        {dados?.map((l) => (
          <tr key={l.id}>
            <td className="px-3 py-2 tabular-nums text-apagado">{l.id}</td>
            <td className="px-3 py-2 whitespace-nowrap text-apagado">{dataHora(l.em)}</td>
            <td className="px-3 py-2">{l.acao}</td>
            <td className="px-3 py-2">{l.entidade}</td>
            <td className="px-3 py-2"><div className="max-w-md truncate font-mono text-xs text-apagado" title={l.dados}>{l.dados}</div></td>
            <td className="px-3 py-2 font-mono text-xs text-apagado">{l.hash.slice(0, 12)}…</td>
          </tr>
        ))}
      </Tabela>
    </>
  );
}
