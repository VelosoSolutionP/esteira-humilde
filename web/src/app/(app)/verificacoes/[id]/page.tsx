"use client";

import { use, useMemo, useState } from "react";
import { ShieldCheck, ShieldAlert } from "lucide-react";
import { api } from "@/lib/api";
import { Aviso, Botao, Campo, Cartao, Numero, Selo, Tabela, Titulo, dataHora, nome, useAcao, useDados } from "@/components/ui";
import { useEu } from "../../layout";

type Achado = { id: string; regra: string; severidade: string; arquivo: string; linha: number | null; trecho: string; descricao: string; temCorrecao: boolean; cobertoPorExcecao: boolean };
type Detalhe = {
  resumo: { id: string; iniciadaEm: string; concluidaEm: string | null; status: string; modoNaHora: string; portao: string | null; arquivosLidos: number; criticos: number; altos: number; medios: number; baixos: number; barrariaSeAtivo: number; cobertosPorExcecao: number; hashEvidencia: string | null; erro: string | null };
  evidenciaIntegra: boolean;
  achados: Achado[];
};

const daquiA = (dias: number) => new Date(Date.now() + dias * 864e5).toISOString().slice(0, 10);

export default function VerificacaoPagina({ params }: { params: Promise<{ id: string }> }) {
  const { id } = use(params);
  const dono = useEu()?.usuario.papel === "Dono";
  const { dados: d, recarregar } = useDados<Detalhe>(`verificacoes/${id}`);
  const acao = useAcao(recarregar);
  const [filtro, setFiltro] = useState("todas");
  const [excecaoDe, setExcecaoDe] = useState<Achado | null>(null);
  const [form, setForm] = useState({ justificativa: "", responsavel: "", chamado: "", validaAte: daquiA(30) });

  const regras = useMemo(() => [...new Set(d?.achados.map((a) => a.regra) ?? [])], [d]);
  if (!d) return <p className="text-apagado">Carregando…</p>;
  const r = d.resumo;
  const lista = d.achados.filter((a) => filtro === "todas" || a.regra === filtro);

  return (
    <>
      <Titulo sub={`${dataHora(r.iniciadaEm)} · ${r.arquivosLidos} arquivos lidos · modo ${nome(r.modoNaHora)}`}>
        Verificação <Selo valor={r.portao ?? r.status} />
      </Titulo>
      <Aviso erro={acao.erro ?? r.erro} aviso={acao.aviso} />

      <div className="grid grid-cols-2 gap-4 lg:grid-cols-5">
        <Numero valor={r.criticos} rotulo="críticas" tom="critico" />
        <Numero valor={r.altos} rotulo="altas" tom="laranja" />
        <Numero valor={r.medios + r.baixos} rotulo="médias e baixas" tom="lilas" />
        <Numero valor={r.barrariaSeAtivo} rotulo="barrariam com o portão ligado" tom="critico" />
        <Numero valor={r.cobertosPorExcecao} rotulo="cobertas por exceção" tom="ok" />
      </div>

      <div className="mt-4 flex items-center gap-2 text-sm">
        {d.evidenciaIntegra ? <ShieldCheck size={16} className="text-ok" /> : <ShieldAlert size={16} className="text-critico" />}
        <span className={d.evidenciaIntegra ? "text-ok" : "text-critico"}>
          {d.evidenciaIntegra ? "Pacote de evidência íntegro" : "Evidência não confere com o hash gravado"}
        </span>
        <span className="truncate font-mono text-xs text-apagado">{r.hashEvidencia}</span>
      </div>

      {excecaoDe && (
        <Cartao className="mt-6 border-laranja/50" titulo="Deixar passar (exceção)">
          <p className="mb-4 text-sm"><Selo valor={excecaoDe.severidade} /> {nome(excecaoDe.regra)} em <span className="font-mono">{excecaoDe.arquivo}</span></p>
          <div className="grid gap-4 md:grid-cols-2">
            <Campo rotulo="Justificativa" value={form.justificativa} onChange={(e) => setForm({ ...form, justificativa: e.target.value })} />
            <Campo rotulo="Responsável pela correção" value={form.responsavel} onChange={(e) => setForm({ ...form, responsavel: e.target.value })} />
            <Campo rotulo="Chamado" value={form.chamado} onChange={(e) => setForm({ ...form, chamado: e.target.value })} placeholder="Redmine #, issue…" />
            <Campo rotulo="Válida até (máx. 180 dias)" type="date" value={form.validaAte} onChange={(e) => setForm({ ...form, validaAte: e.target.value })} />
          </div>
          <div className="mt-4 flex gap-2">
            <Botao disabled={acao.ocupado} onClick={() => acao.executar(async () => {
              await api("excecoes", { corpo: { achadoId: excecaoDe.id, ...form } });
              setExcecaoDe(null);
            }, () => "Exceção aprovada. Vale a partir da próxima verificação.")}>Aprovar exceção</Botao>
            <Botao variante="fantasma" onClick={() => setExcecaoDe(null)}>Cancelar</Botao>
          </div>
        </Cartao>
      )}

      <div className="mb-3 mt-6 flex flex-wrap gap-2">
        {["todas", ...regras].map((g) => (
          <Botao key={g} variante={filtro === g ? "secundario" : "fantasma"} onClick={() => setFiltro(g)}>
            {g === "todas" ? `Todas (${d.achados.length})` : `${nome(g)} (${d.achados.filter((a) => a.regra === g).length})`}
          </Botao>
        ))}
      </div>

      <Tabela cabecalho={["Sev.", "Regra", "Onde", "O que", ""]} vazio={lista.length === 0}>
        {lista.map((a) => (
          <tr key={a.id} className={a.cobertoPorExcecao ? "opacity-50" : ""}>
            <td className="px-3 py-2 align-top"><Selo valor={a.severidade} /></td>
            <td className="px-3 py-2 align-top text-xs">{nome(a.regra)}</td>
            <td className="px-3 py-2 align-top">
              <div className="font-mono text-xs">{a.arquivo}{a.linha ? `:${a.linha}` : ""}</div>
              <div className="mt-1 max-w-md truncate font-mono text-xs text-apagado" title={a.trecho}>{a.trecho}</div>
            </td>
            <td className="px-3 py-2 align-top text-xs text-apagado">
              {a.descricao}
              {a.cobertoPorExcecao && <span className="ml-1 text-ok">(coberto por exceção)</span>}
            </td>
            <td className="px-3 py-2 align-top text-right">
              {dono && !a.cobertoPorExcecao && <Botao variante="fantasma" onClick={() => setExcecaoDe(a)}>Exceção</Botao>}
            </td>
          </tr>
        ))}
      </Tabela>
    </>
  );
}
