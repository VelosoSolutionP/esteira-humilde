"use client";

import Link from "next/link";
import { Cartao, Nota, Numero, Selo, Tabela, Titulo, dataHora, useDados } from "@/components/ui";

type Agente = { id: string; nome: string; host: string; online: boolean; revogado: boolean; ultima: null | { id: string; nota: number; criticos: number; altos: number; recebidaEm: string } };

type Painel = {
  historias: number;
  regressao: number;
  vencendo: number;
  casos: { status: string; total: number }[];
  defeitos: { status: string; total: number }[];
  projetos: {
    id: string;
    nome: string;
    modoPortao: string;
    ultima: null | { id: string; iniciadaEm: string; portao: string; criticos: number; altos: number; medios: number; baixos: number; barrariaSeAtivo: number; arquivosLidos: number };
  }[];
};


export default function PainelPagina() {
  const { dados: p, erro } = useDados<Painel>("painel");
  const { dados: agentes } = useDados<Agente[]>("agentes");
  if (erro) return <p className="text-critico">{erro}</p>;
  if (!p) return <p className="text-apagado">Carregando…</p>;

  const ativos = (agentes ?? []).filter((a) => !a.revogado);
  const comNota = ativos.filter((a) => a.ultima);
  const pior = comNota.length ? Math.min(...comNota.map((a) => a.ultima!.nota)) : null;
  const criticos = comNota.reduce((t, a) => t + a.ultima!.criticos, 0);
  const altos = comNota.reduce((t, a) => t + a.ultima!.altos, 0);
  return (
    <>
      <Titulo sub="Sua infraestrutura agora: o que está exposto, o que pode cair e o que espera a decisão de uma pessoa.">Painel</Titulo>
      <div className="grid grid-cols-2 gap-4 lg:grid-cols-4">
        <Numero valor={<Nota valor={pior} />} rotulo="pior nota entre os servidores" />
        <Numero valor={`${ativos.filter((a) => a.online).length}/${ativos.length}`} rotulo="agentes online" tom="ok" />
        <Numero valor={criticos} rotulo="riscos críticos agora" tom="critico" />
        <Numero valor={altos} rotulo="riscos altos agora" tom="laranja" />
      </div>

      <Cartao className="mt-6" titulo="Servidores (última descoberta)">
        <Tabela cabecalho={["Servidor", "Situação", "Nota", "Crít.", "Altas", "Quando"]} vazio={ativos.length === 0}>
          {ativos.map((a) => (
            <tr key={a.id}>
              <td className="px-3 py-2 font-medium">
                {a.ultima ? <Link className="hover:text-laranja" href={`/descobertas/${a.ultima.id}`}>{a.nome}</Link> : a.nome}
                <div className="text-xs font-normal text-apagado">{a.host}</div>
              </td>
              <td className="px-3 py-2"><Selo valor={a.online ? "Online" : "Offline"} /></td>
              <td className="px-3 py-2 text-lg"><Nota valor={a.ultima?.nota} /></td>
              <td className="px-3 py-2 tabular-nums text-critico">{a.ultima?.criticos ?? "—"}</td>
              <td className="px-3 py-2 tabular-nums text-alto">{a.ultima?.altos ?? "—"}</td>
              <td className="px-3 py-2 text-apagado">{dataHora(a.ultima?.recebidaEm)}</td>
            </tr>
          ))}
        </Tabela>
        {ativos.length === 0 && <p className="mt-3 text-sm text-apagado">Nenhum agente ainda. <Link href="/agentes" className="text-laranja">Instale o primeiro</Link>.</p>}
      </Cartao>

      <Cartao className="mt-6" titulo="Repositórios do painel: portão (última verificação)">
        <Tabela cabecalho={["Projeto", "Modo", "Portão", "Crít.", "Altas", "Médias", "Baixas", "Barraria se ativo", "Quando"]} vazio={p.projetos.length === 0}>
          {p.projetos.map((x) => (
            <tr key={x.id}>
              <td className="px-3 py-2 font-medium">
                {x.ultima ? <Link className="hover:text-laranja" href={`/verificacoes/${x.ultima.id}`}>{x.nome}</Link> : x.nome}
              </td>
              <td className="px-3 py-2"><Selo valor={x.modoPortao} /></td>
              <td className="px-3 py-2"><Selo valor={x.ultima?.portao} /></td>
              <td className="px-3 py-2 tabular-nums text-critico">{x.ultima?.criticos ?? "—"}</td>
              <td className="px-3 py-2 tabular-nums text-alto">{x.ultima?.altos ?? "—"}</td>
              <td className="px-3 py-2 tabular-nums text-medio">{x.ultima?.medios ?? "—"}</td>
              <td className="px-3 py-2 tabular-nums text-apagado">{x.ultima?.baixos ?? "—"}</td>
              <td className="px-3 py-2 tabular-nums">{x.ultima?.barrariaSeAtivo ?? "—"}</td>
              <td className="px-3 py-2 text-apagado">{dataHora(x.ultima?.iniciadaEm)}</td>
            </tr>
          ))}
        </Tabela>
      </Cartao>
    </>
  );
}
