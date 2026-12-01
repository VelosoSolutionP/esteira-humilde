"use client";

import Link from "next/link";
import { use, useMemo, useState } from "react";
import { CheckCircle2, ChevronDown, ChevronRight, Info, ShieldAlert, ShieldCheck } from "lucide-react";
import { Botao, Cartao, Nota, Numero, Selo, Titulo, cx, dataHora, nome, useDados } from "@/components/ui";

type Risco = {
  id: string; codigo: string; categoria: string; severidade: string; ativo: string; detalhe: string;
  arquivo: string | null; linha: number | null; trecho: string | null; novo: boolean;
  titulo: string; porque: string; comoCorrigir: string; referencia: string;
};
type Detalhe = {
  id: string; recebidaEm: string; coletadaEm: string; nota: number; criticos: number; altos: number; medios: number; baixos: number;
  novos: number; resolvidos: number; hashInventario: string; integra: boolean;
  agente: { id: string; nome: string; host: string };
  avisos: string[];
  resumo: {
    servidor: null | { nome: string; sistema: string | null; kernel: string | null; horasLigado: number | null; portas: number; firewall: { ferramenta: string | null; ativo: boolean | null }; discos: { ponto: string; totalBytes: number; livreBytes: number }[] };
    containers: number; rodando: number; certificados: number;
    repositorios: { caminho: string; provedor: string | null; pipelines: string[]; stack: string[]; arquivosLidos: number }[];
    contasGit: { provedor: string; conta: string; conectou: boolean; repos: number }[];
  };
  riscos: Risco[];
  resolvidosDesdeAnterior: { codigo: string; titulo: string; ativo: string; detalhe: string }[];
};

const CATEGORIAS = ["Invasao", "Queda", "Vazamento", "Perda"] as const;
const SEV = ["Critica", "Alta", "Media", "Baixa"];

/** Mesmo problema em vários arquivos do mesmo ativo vira um grupo (ex.: 40 bibliotecas vulneráveis). */
type Grupo = { chave: string; codigo: string; ativo: string; severidade: string; categoria: string; titulo: string; porque: string; comoCorrigir: string; referencia: string; itens: Risco[]; novo: boolean };

export default function DescobertaPagina({ params }: { params: Promise<{ id: string }> }) {
  const { id } = use(params);
  const { dados: d, erro } = useDados<Detalhe>(`descobertas/${id}`);
  const [categoria, setCategoria] = useState<string>("todas");
  const [abertos, setAbertos] = useState<Set<string>>(new Set());

  const grupos = useMemo(() => {
    const m = new Map<string, Grupo>();
    for (const r of d?.riscos ?? []) {
      const k = `${r.codigo}|${r.ativo}`;
      const g = m.get(k);
      if (g) {
        g.itens.push(r);
        g.novo ||= r.novo;
        if (SEV.indexOf(r.severidade) < SEV.indexOf(g.severidade)) g.severidade = r.severidade;
      } else {
        m.set(k, { chave: k, codigo: r.codigo, ativo: r.ativo, severidade: r.severidade, categoria: r.categoria, titulo: r.titulo, porque: r.porque, comoCorrigir: r.comoCorrigir, referencia: r.referencia, itens: [r], novo: r.novo });
      }
    }
    return [...m.values()].sort((a, b) => SEV.indexOf(a.severidade) - SEV.indexOf(b.severidade) || a.ativo.localeCompare(b.ativo));
  }, [d]);

  if (erro) return <p className="text-critico">{erro}</p>;
  if (!d) return <p className="text-apagado">Carregando…</p>;

  const visiveis = grupos.filter((g) => categoria === "todas" || g.categoria === categoria);
  const s = d.resumo.servidor;
  const alternar = (k: string) => setAbertos((x) => { const n = new Set(x); if (n.has(k)) n.delete(k); else n.add(k); return n; });

  return (
    <>
      <Titulo sub={`${d.agente.host} · coletado ${dataHora(d.coletadaEm)}`}>
        <Link href={`/agentes/${d.agente.id}`} className="text-apagado hover:text-laranja">{d.agente.nome}</Link> / Diagnóstico
      </Titulo>

      <div className="grid gap-4 lg:grid-cols-[220px_1fr]">
        <div className="rounded-xl border border-borda bg-painel p-5 text-center">
          <Nota valor={d.nota} grande />
          <div className="mt-1 text-sm text-apagado">nota de 0 a 100</div>
          <div className="mt-3 text-xs text-apagado">
            {d.novos > 0 && <span className="text-laranja">+{d.novos} novos</span>}
            {d.novos > 0 && d.resolvidos > 0 && " · "}
            {d.resolvidos > 0 && <span className="text-ok">{d.resolvidos} resolvidos</span>}
          </div>
        </div>
        <div className="grid grid-cols-2 gap-4 lg:grid-cols-4">
          <Numero valor={d.criticos} rotulo="críticos" tom="critico" />
          <Numero valor={d.altos} rotulo="altos" tom="laranja" />
          <Numero valor={d.medios} rotulo="médios" tom="lilas" />
          <Numero valor={d.baixos} rotulo="baixos" tom="ok" />
        </div>
      </div>

      <Cartao className="mt-4" titulo="O que o agente encontrou">
        <div className="grid gap-4 text-sm md:grid-cols-3">
          <div>
            <div className="text-apagado">Servidor</div>
            {s ? (
              <>
                <div className="font-medium">{s.nome}</div>
                <div className="text-xs text-apagado">{s.sistema ?? "?"} · kernel {s.kernel ?? "?"} · ligado há {s.horasLigado ?? "?"} h</div>
                <div className="text-xs text-apagado">
                  {s.portas} porta(s) para fora · firewall {s.firewall.ferramenta ?? "nenhum"} {s.firewall.ativo === true ? "ativo" : s.firewall.ativo === false ? "desligado" : ""}
                </div>
                {s.discos.map((x) => (
                  <div key={x.ponto} className="text-xs text-apagado">disco {x.ponto}: {Math.round(100 * (1 - x.livreBytes / x.totalBytes))}% usado</div>
                ))}
              </>
            ) : <div className="text-apagado">—</div>}
          </div>
          <div>
            <div className="text-apagado">Containers</div>
            <div className="font-medium">{d.resumo.rodando} rodando de {d.resumo.containers}</div>
            <div className="mt-2 text-apagado">Certificados conferidos</div>
            <div className="font-medium">{d.resumo.certificados}</div>
            {d.resumo.contasGit.map((c) => (
              <div key={c.provedor} className="text-xs text-apagado">{c.provedor} {c.conta}: {c.conectou ? `${c.repos} repositórios` : "não conectou"}</div>
            ))}
          </div>
          <div>
            <div className="text-apagado">Repositórios lidos</div>
            {d.resumo.repositorios.length === 0 && <div className="text-apagado">—</div>}
            {d.resumo.repositorios.map((r) => (
              <div key={r.caminho} className="text-xs">
                <span className="font-medium">{r.caminho}</span>
                <span className="text-apagado"> · {r.stack.join(", ") || "?"} · {r.pipelines.length ? `esteira: ${r.pipelines.length} arquivo(s)` : "sem esteira"}</span>
              </div>
            ))}
          </div>
        </div>
        <div className="mt-4 flex items-center gap-2 border-t border-borda pt-3 text-xs">
          {d.integra ? <ShieldCheck size={14} className="text-ok" /> : <ShieldAlert size={14} className="text-critico" />}
          <span className={d.integra ? "text-ok" : "text-critico"}>{d.integra ? "Inventário íntegro" : "Inventário não confere com o hash gravado"}</span>
          <span className="truncate font-mono text-apagado">{d.hashInventario}</span>
        </div>
      </Cartao>

      <div className="mb-3 mt-6 flex flex-wrap gap-2">
        {["todas", ...CATEGORIAS].map((c) => {
          const n = c === "todas" ? grupos.length : grupos.filter((g) => g.categoria === c).length;
          return (
            <Botao key={c} variante={categoria === c ? "secundario" : "fantasma"} onClick={() => setCategoria(c)}>
              {c === "todas" ? "Todos" : nome(c)} ({n})
            </Botao>
          );
        })}
      </div>

      {visiveis.length === 0 && (
        <Cartao><p className="flex items-center gap-2 text-sm text-ok"><CheckCircle2 size={16} /> Nenhum risco nesta categoria.</p></Cartao>
      )}

      <div className="space-y-3">
        {visiveis.map((g) => {
          const aberto = abertos.has(g.chave);
          const varios = g.itens.length > 1;
          const primeiro = g.itens[0]!;
          return (
            <section key={g.chave} className={cx("rounded-xl border bg-painel p-4", g.severidade === "Critica" ? "border-critico/40" : "border-borda")}>
              <div className="flex flex-wrap items-center gap-2">
                <Selo valor={g.severidade} />
                <Selo valor={g.categoria} />
                <span className="font-medium">{g.titulo}</span>
                {varios && <span className="text-xs text-apagado">({g.itens.length} ocorrências)</span>}
                {g.novo && <span className="rounded bg-laranja/20 px-1.5 text-xs text-laranja">novo</span>}
                <span className="ml-auto text-xs text-apagado">{g.ativo}</span>
              </div>
              {!varios && <p className="mt-2 text-sm">{primeiro.detalhe}</p>}

              <div className="mt-3 grid gap-3 text-sm md:grid-cols-2">
                <div>
                  <div className="text-xs font-semibold uppercase tracking-wider text-apagado">Por quê</div>
                  <p className="mt-1">{g.porque}</p>
                </div>
                <div>
                  <div className="text-xs font-semibold uppercase tracking-wider text-apagado">Como corrigir</div>
                  <p className="mt-1">{g.comoCorrigir}</p>
                  <p className="mt-1 text-xs text-apagado">Referência: {g.referencia} · regra {g.codigo}</p>
                </div>
              </div>

              {(varios || primeiro.arquivo) && (
                <button onClick={() => alternar(g.chave)} className="mt-3 flex items-center gap-1 text-xs text-lilas hover:text-laranja">
                  {aberto ? <ChevronDown size={14} /> : <ChevronRight size={14} />} {aberto ? "Esconder" : "Ver"} onde está
                </button>
              )}
              {aberto && (
                <ul className="mt-2 space-y-1.5 border-t border-borda pt-2">
                  {g.itens.map((r) => (
                    <li key={r.id} className="text-xs">
                      {r.arquivo && <span className="font-mono">{r.arquivo}{r.linha ? `:${r.linha}` : ""}</span>}
                      {varios && <span className="ml-2"><Selo valor={r.severidade} /> {r.detalhe}</span>}
                      {r.trecho && <div className="mt-0.5 truncate font-mono text-apagado" title={r.trecho}>{r.trecho}</div>}
                    </li>
                  ))}
                </ul>
              )}
            </section>
          );
        })}
      </div>

      {d.resolvidosDesdeAnterior.length > 0 && (
        <Cartao className="mt-6" titulo="Resolvido desde a descoberta anterior">
          <ul className="space-y-1 text-sm">
            {d.resolvidosDesdeAnterior.map((r, i) => (
              <li key={i} className="flex items-center gap-2"><CheckCircle2 size={14} className="text-ok" /> {r.titulo} <span className="text-xs text-apagado">· {r.ativo}</span></li>
            ))}
          </ul>
        </Cartao>
      )}

      {d.avisos.length > 0 && (
        <Cartao className="mt-6" titulo={<span className="flex items-center gap-2"><Info size={14} /> Avisos (o que o agente não conseguiu ver ou ignorou de propósito)</span>}>
          <ul className="list-disc space-y-1 pl-5 text-sm text-apagado">
            {d.avisos.map((a, i) => <li key={i}>{a}</li>)}
          </ul>
        </Cartao>
      )}
    </>
  );
}
