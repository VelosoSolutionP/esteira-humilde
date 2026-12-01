"use client";

import { api } from "@/lib/api";
import { Botao, useAcao } from "@/components/ui";
import { useEu } from "@/app/(app)/layout";

export type Defeito = {
  id: string; titulo: string; descricao?: string | null; status: string; severidade: string;
  casoId: string | null; daExploracao: boolean; historiaId: string; historia?: string; criadoEm: string;
};

/** Os botões do ciclo do Defeito. A API confere papel e regra; aqui só mostra o que faz sentido. */
export function BotoesDefeito({ d, casos, acao }: { d: Defeito; casos?: { id: string; titulo: string }[]; acao: ReturnType<typeof useAcao> }) {
  const papel = useEu()?.usuario.papel;
  const qa = papel === "Dono" || papel === "Qa";
  const dev = papel === "Dono" || papel === "Dev";
  const fazer = (rota: string, ok: string, corpo?: unknown) =>
    acao.executar(() => api(`defeitos/${d.id}/${rota}`, { metodo: "POST", corpo }), () => ok);

  return (
    <div className="flex flex-wrap items-center gap-2">
      {d.status === "Rascunho" && qa && (
        <>
          <Botao disabled={acao.ocupado} onClick={() => fazer("publicar", "Defeito publicado para o time.")}>Publicar</Botao>
          <Botao variante="fantasma" disabled={acao.ocupado} onClick={() => fazer("descartar", "Rascunho descartado.")}>Descartar</Botao>
        </>
      )}
      {d.status === "Aberto" && dev && (
        <Botao variante="secundario" disabled={acao.ocupado} onClick={() => fazer("corrigido", "Marcado como corrigido. Agora o QA retesta 3 vezes.")}>Marquei como corrigido</Botao>
      )}
      {d.status === "CorrigidoPeloDev" && qa && (
        <Botao disabled={acao.ocupado} onClick={() => fazer("fechar", "Defeito fechado com reteste 3 de 3.")}>Fechar</Botao>
      )}
      {!d.casoId && qa && casos && casos.length > 0 && d.status !== "Fechado" && d.status !== "Descartado" && (
        <select
          defaultValue=""
          onChange={(e) => e.target.value && fazer("vincular", "Caso vinculado para o reteste.", { casoId: e.target.value })}
          className="rounded-lg border border-borda bg-fundo px-2 py-1 text-xs"
        >
          <option value="">Vincular caso para reteste…</option>
          {casos.map((c) => <option key={c.id} value={c.id}>{c.titulo}</option>)}
        </select>
      )}
    </div>
  );
}
