"use client";

import Link from "next/link";
import { useState } from "react";
import { Plus } from "lucide-react";
import { api } from "@/lib/api";
import { Area, Aviso, Botao, Campo, Cartao, Escolha, Tabela, Titulo, dataHora, useAcao, useDados } from "@/components/ui";
import { useEu } from "../layout";

type Historia = { id: string; projetoId: string; codigo: string; titulo: string; criadoEm: string; casos: number; aprovados: number; reprovados: number; bloqueados: number };
type Projeto = { id: string; nome: string };

export default function Historias() {
  const eu = useEu();
  const podeCriar = eu && ["Dono", "Qa"].includes(eu.usuario.papel);
  const { dados: projetos } = useDados<Projeto[]>("projetos");
  const { dados, recarregar } = useDados<Historia[]>("historias");
  const acao = useAcao(recarregar);
  const [aberto, setAberto] = useState(false);
  const [f, setF] = useState({ projetoId: "", codigo: "", titulo: "", descricao: "", criteriosAceite: "" });
  const nomeProjeto = (id: string) => projetos?.find((p) => p.id === id)?.nome ?? "—";

  return (
    <>
      <Titulo
        sub="A história do usuário (HU) é o requisito que o cliente aprova. Cada caso é testado como o cliente vai usar."
        acoes={podeCriar && <Botao onClick={() => setAberto((v) => !v)}><Plus size={16} /> História</Botao>}
      >
        Histórias e casos
      </Titulo>
      <Aviso erro={acao.erro} aviso={acao.aviso} />
      {aberto && (
        <Cartao className="mb-6" titulo="Nova história">
          <div className="grid gap-4 md:grid-cols-3">
            <Escolha rotulo="Projeto" valor={f.projetoId} mudar={(v) => setF({ ...f, projetoId: v })}
              opcoes={[["", "Escolha…"], ...(projetos ?? []).map((p) => [p.id, p.nome] as [string, string])]} />
            <Campo rotulo="Código" value={f.codigo} onChange={(e) => setF({ ...f, codigo: e.target.value })} placeholder="US-010" />
            <Campo rotulo="Título" value={f.titulo} onChange={(e) => setF({ ...f, titulo: e.target.value })} />
          </div>
          <div className="mt-4 grid gap-4 md:grid-cols-2">
            <Area rotulo="Descrição" valor={f.descricao} mudar={(v) => setF({ ...f, descricao: v })} />
            <Area rotulo="Critérios de aceite" valor={f.criteriosAceite} mudar={(v) => setF({ ...f, criteriosAceite: v })} />
          </div>
          <Botao className="mt-4" disabled={acao.ocupado || !f.projetoId} onClick={() => acao.executar(async () => {
            await api("historias", { corpo: f });
            setAberto(false);
            setF({ projetoId: f.projetoId, codigo: "", titulo: "", descricao: "", criteriosAceite: "" });
          }, () => "História criada.")}>Criar</Botao>
        </Cartao>
      )}
      <Tabela cabecalho={["Código", "Título", "Projeto", "Casos", "Aprovados", "Reprovados", "Bloqueados", "Criada"]} vazio={dados?.length === 0}>
        {dados?.map((h) => (
          <tr key={h.id} className="hover:bg-painel-2">
            <td className="px-3 py-2 font-mono text-xs"><Link className="text-laranja hover:underline" href={`/historias/${h.id}`}>{h.codigo}</Link></td>
            <td className="px-3 py-2"><Link href={`/historias/${h.id}`}>{h.titulo}</Link></td>
            <td className="px-3 py-2 text-apagado">{nomeProjeto(h.projetoId)}</td>
            <td className="px-3 py-2 tabular-nums">{h.casos}</td>
            <td className="px-3 py-2 tabular-nums text-ok">{h.aprovados}</td>
            <td className="px-3 py-2 tabular-nums text-critico">{h.reprovados}</td>
            <td className="px-3 py-2 tabular-nums text-medio">{h.bloqueados}</td>
            <td className="px-3 py-2 text-apagado">{dataHora(h.criadoEm)}</td>
          </tr>
        ))}
      </Tabela>
    </>
  );
}
