"use client";

import { useState } from "react";
import { LifeBuoy } from "lucide-react";
import { Cartao, Escolha, Tabela, Titulo, cx, useDados } from "@/components/ui";

type Voltas = { reabriu: number; esteiraBarrou: number; hotfix: number; qaReprovou: number; total: number };
type Tarefa = {
  repositorio: string; tarefa: string; dev: string | null; tipo: string | null; titulo: string | null; ultimoPr: number | null;
  inicio: string | null; prAberto: string | null; emDev: string | null; emHml: string | null; emProd: string | null;
  voltas: Voltas; precisaAjuda: boolean;
  horasDesenvolvimento: number | null; horasRevisao: number | null; horasAteHml: number | null; horasHomologacao: number | null;
  horasTotal: number | null; situacao: string;
};
type Dev = { dev: string; tarefas: number; emProducao: number; medianaHorasAteDev: number | null; medianaHorasAteHml: number | null; medianaHorasAteProd: number | null; voltas: number; precisamAjuda: number };
type Dora = {
  deploysProducao: number; deploysPorSemana: number; faixaFrequencia: string; leadTimeHoras: number | null; faixaLeadTime: string;
  hotfixes: number; taxaFalha: number | null; faixaTaxaFalha: string; restauracaoHoras: number | null; faixaRestauracao: string;
};
type Etapa = { nome: string; explicacao: string; medianaHoras: number | null; amostras: number };
type Resumo = { desde: string; dias: number; repositorios: string[]; dora: Dora; etapas: Etapa[]; tarefas: Tarefa[]; devs: Dev[]; avisarEm: number; contar: string[] };

// Paleta das etapas validada (daltonismo, contraste e luminosidade) contra o fundo do painel #18151f.
const ETAPAS = [
  { chave: "horasDesenvolvimento", nome: "Desenvolvimento", cor: "#9d6cf0" },
  { chave: "horasRevisao", nome: "Revisão e esteira", cor: "#00a888" },
  { chave: "horasAteHml", nome: "Espera em dev", cor: "#e2650c" },
  { chave: "horasHomologacao", nome: "Homologação", cor: "#d0509f" },
] as const;

const NOME_VOLTA: Record<string, string> = { reabriu: "reabriu", esteira_barrou: "esteira barrou", hotfix: "hotfix", qa_reprovou: "QA reprovou" };

function duracao(h: number | null | undefined): string {
  if (h == null) return "—";
  if (h < 1) return `${Math.max(1, Math.round(h * 60))} min`;
  if (h < 24) return `${(Math.round(h * 10) / 10).toLocaleString("pt-BR")} h`;
  const d = Math.floor(h / 24);
  const r = Math.round(h - d * 24);
  return r ? `${d} d ${r} h` : `${d} d`;
}

/** Dia e hora sem o ano (o período já diz o ano), para a tabela caber. */
const quando = (s: string | null) =>
  s ? new Date(s).toLocaleString("pt-BR", { day: "2-digit", month: "2-digit", hour: "2-digit", minute: "2-digit", timeZone: "America/Sao_Paulo" }) : "—";

const FAIXA_TOM: Record<string, string> = { Elite: "text-ok", Alta: "text-ok", "Média": "text-medio", Baixa: "text-critico", "Sem dado": "text-apagado" };

function Kpi({ valor, rotulo, faixa, nota }: { valor: string; rotulo: string; faixa: string; nota: string }) {
  return (
    <div className="rounded-xl border border-borda bg-painel p-5">
      <div className="text-xs uppercase tracking-wider text-apagado">{rotulo}</div>
      <div className="mt-2 text-3xl font-bold tabular-nums text-prata">{valor}</div>
      <div className="mt-1 text-xs text-apagado">
        Faixa DORA: <span className={cx("font-semibold", FAIXA_TOM[faixa])}>{faixa}</span> · {nota}
      </div>
    </div>
  );
}

function Legenda() {
  return (
    <div className="mb-3 flex flex-wrap gap-x-4 gap-y-1 text-xs text-apagado">
      {ETAPAS.map((e) => (
        <span key={e.chave} className="inline-flex items-center gap-1.5">
          <span className="inline-block h-2.5 w-2.5 rounded-sm" style={{ background: e.cor }} />
          {e.nome}
        </span>
      ))}
    </div>
  );
}

/** Barra fina por tarefa: cada etapa na escala comum (a maior tarefa visível ocupa a largura toda). */
function BarraEtapas({ t, escala }: { t: Tarefa; escala: number }) {
  const partes = ETAPAS.map((e) => ({ ...e, h: t[e.chave] ?? 0 })).filter((p) => p.h > 0);
  if (partes.length === 0 || escala <= 0) return <span className="text-xs text-apagado">sem medição</span>;
  return (
    <div className="flex h-2.5 w-full min-w-32 gap-[2px]" role="img"
      aria-label={partes.map((p) => `${p.nome}: ${duracao(p.h)}`).join("; ")}>
      {partes.map((p, i) => (
        <span key={p.chave} title={`${p.nome}: ${duracao(p.h)}`}
          className={cx("h-full", i === 0 && "rounded-l", i === partes.length - 1 && "rounded-r")}
          style={{ width: `${(100 * p.h) / escala}%`, minWidth: 3, background: p.cor }} />
      ))}
    </div>
  );
}

function SeloVoltas({ v, contar }: { v: Voltas; contar: string[] }) {
  const partes = ([["reabriu", v.reabriu], ["esteira_barrou", v.esteiraBarrou], ["hotfix", v.hotfix], ["qa_reprovou", v.qaReprovou]] as const)
    .filter(([k, n]) => n > 0 && contar.includes(k));
  if (partes.length === 0) return <span className="text-apagado">0</span>;
  return (
    <span>
      <b className="tabular-nums">{v.total}</b>
      <span className="block text-xs text-apagado">{partes.map(([k, n]) => `${NOME_VOLTA[k]} ${n}`).join(" · ")}</span>
    </span>
  );
}

export default function EntregasPagina() {
  const [dias, setDias] = useState("90");
  const [repo, setRepo] = useState("");
  const { dados: r, erro } = useDados<Resumo>(`entregas?dias=${dias}${repo ? `&repositorio=${encodeURIComponent(repo)}` : ""}`);
  if (erro) return <p className="text-critico">{erro}</p>;
  if (!r) return <p className="text-apagado">Carregando…</p>;

  const ajuda = r.tarefas.filter((t) => t.precisaAjuda);
  const escala = Math.max(0, ...r.tarefas.map((t) => ETAPAS.reduce((s, e) => s + (t[e.chave] ?? 0), 0)));
  const d = r.dora;
  return (
    <>
      <Titulo sub="Quanto tempo cada tarefa leva até dev, hml e produção, quem está travado e como o time entrega. Lido do registro da esteira (branch auditoria).">
        Entregas
      </Titulo>

      <div className="mb-6 flex flex-wrap items-end gap-3">
        <div className="w-56">
          <Escolha rotulo="Repositório" valor={repo} mudar={setRepo} opcoes={[["", "Todos"], ...r.repositorios.map((x) => [x, x] as [string, string])]} />
        </div>
        <div className="w-40">
          <Escolha rotulo="Período" valor={dias} mudar={setDias} opcoes={[["30", "30 dias"], ["90", "90 dias"], ["180", "180 dias"], ["365", "1 ano"]]} />
        </div>
      </div>

      {r.tarefas.length === 0 && (
        <Cartao className="mb-6">
          <p className="text-sm text-apagado">
            Nenhuma entrega no período. Os dados chegam pelo agente (com <code>PE_GITHUB_TOKEN</code>) a partir da branch <code>auditoria</code> dos
            repositórios com a esteira, e a tarefa vem do nome da branch: <code>fix/seu.nome/9999</code>.
          </p>
        </Cartao>
      )}

      <div className="grid grid-cols-1 gap-4 sm:grid-cols-2 lg:grid-cols-4">
        <Kpi rotulo="Deploys em produção" valor={`${d.deploysPorSemana.toLocaleString("pt-BR")}/sem`} faixa={d.faixaFrequencia} nota={`${d.deploysProducao} no período`} />
        <Kpi rotulo="Lead time (commit → produção)" valor={duracao(d.leadTimeHoras)} faixa={d.faixaLeadTime} nota="mediana das tarefas" />
        <Kpi rotulo="Taxa de falha" valor={d.taxaFalha == null ? "—" : `${d.taxaFalha.toLocaleString("pt-BR")}%`} faixa={d.faixaTaxaFalha} nota={`${d.hotfixes} hotfix(es)`} />
        <Kpi rotulo="Tempo de restauração" valor={duracao(d.restauracaoHoras)} faixa={d.faixaRestauracao} nota="hotfix até produção" />
      </div>
      <p className="mt-2 text-xs text-apagado">
        Faixas de referência do relatório DORA 2023. Taxa de falha = hotfixes ÷ deploys em produção.
      </p>

      <Cartao className="mt-6" titulo={<span className="inline-flex items-center gap-2"><LifeBuoy size={14} className="text-critico" /> Precisam de ajuda ({ajuda.length})</span>}>
        {ajuda.length === 0 ? (
          <p className="text-sm text-apagado">Nenhuma tarefa voltou {r.avisarEm} vezes ou mais no período.</p>
        ) : (
          <ul className="space-y-3">
            {ajuda.map((t) => (
              <li key={`${t.repositorio}/${t.tarefa}`} className="rounded-lg border border-critico/40 bg-critico/5 p-3 text-sm">
                <div className="font-medium">
                  Tarefa {t.tarefa} · {t.dev ?? "dev não identificado"} <span className="text-apagado">· {t.repositorio}</span>
                </div>
                <div className="mt-1 text-apagado">
                  Voltou {t.voltas.total} vezes: {(([["reabriu", t.voltas.reabriu], ["esteira_barrou", t.voltas.esteiraBarrou], ["hotfix", t.voltas.hotfix], ["qa_reprovou", t.voltas.qaReprovou]] as const)
                    .filter(([k, n]) => n > 0 && r.contar.includes(k)).map(([k, n]) => `${NOME_VOLTA[k]} ${n}`).join(", "))}. {t.situacao}.
                  Tech lead e gestor avisados pela esteira (issue) e pelos canais configurados.
                </div>
              </li>
            ))}
          </ul>
        )}
      </Cartao>

      <Cartao className="mt-6" titulo="Tempo mediano por etapa">
        <div className="grid grid-cols-1 gap-3 sm:grid-cols-2 lg:grid-cols-5">
          {r.etapas.map((e, i) => (
            <div key={e.nome} className="rounded-lg border border-borda p-3">
              <div className="flex items-center gap-1.5 text-xs text-apagado">
                {ETAPAS[i] && e.nome !== "Total" && <span className="inline-block h-2.5 w-2.5 rounded-sm" style={{ background: ETAPAS[i].cor }} />}
                {e.nome}
              </div>
              <div className="mt-1 text-xl font-semibold tabular-nums">{duracao(e.medianaHoras)}</div>
              <div className="mt-1 text-xs text-apagado">{e.explicacao} · {e.amostras} tarefa(s)</div>
            </div>
          ))}
        </div>
      </Cartao>

      <Cartao className="mt-6" titulo="Tarefas">
        <Legenda />
        <Tabela cabecalho={["Tarefa", "Dev", "Situação", "Em dev", "Em hml", "Em prod", "Total", "Etapas", "Voltas"]} vazio={r.tarefas.length === 0}>
          {r.tarefas.map((t) => (
            <tr key={`${t.repositorio}/${t.tarefa}`} className={t.precisaAjuda ? "bg-critico/5" : undefined}>
              <td className="px-3 py-2 font-medium">
                {t.tarefa}
                <div className="max-w-44 truncate text-xs font-normal text-apagado" title={t.titulo ?? undefined}>
                  {t.tipo} · {t.repositorio}{t.ultimoPr ? ` · PR #${t.ultimoPr}` : ""}
                </div>
              </td>
              <td className="px-3 py-2">{t.dev ?? "—"}</td>
              <td className="px-3 py-2 whitespace-nowrap">{t.situacao}</td>
              <td className="px-3 py-2 whitespace-nowrap text-apagado">{quando(t.emDev)}</td>
              <td className="px-3 py-2 whitespace-nowrap text-apagado">{quando(t.emHml)}</td>
              <td className="px-3 py-2 whitespace-nowrap text-apagado">{quando(t.emProd)}</td>
              <td className="px-3 py-2 whitespace-nowrap tabular-nums">{duracao(t.horasTotal)}</td>
              <td className="px-3 py-2 w-40"><BarraEtapas t={t} escala={escala} /></td>
              <td className="px-3 py-2 min-w-28"><SeloVoltas v={t.voltas} contar={r.contar} /></td>
            </tr>
          ))}
        </Tabela>
      </Cartao>

      <Cartao className="mt-6" titulo="Por dev">
        <Tabela cabecalho={["Dev", "Tarefas", "Em produção", "Até dev (mediana)", "Até hml", "Até produção", "Voltas", "Precisaram de ajuda"]} vazio={r.devs.length === 0}>
          {r.devs.map((x) => (
            <tr key={x.dev}>
              <td className="px-3 py-2 font-medium">{x.dev}</td>
              <td className="px-3 py-2 tabular-nums">{x.tarefas}</td>
              <td className="px-3 py-2 tabular-nums">{x.emProducao}</td>
              <td className="px-3 py-2 tabular-nums">{duracao(x.medianaHorasAteDev)}</td>
              <td className="px-3 py-2 tabular-nums">{duracao(x.medianaHorasAteHml)}</td>
              <td className="px-3 py-2 tabular-nums">{duracao(x.medianaHorasAteProd)}</td>
              <td className="px-3 py-2 tabular-nums">{x.voltas}</td>
              <td className={cx("px-3 py-2 tabular-nums", x.precisamAjuda > 0 && "font-semibold text-critico")}>{x.precisamAjuda}</td>
            </tr>
          ))}
        </Tabela>
        <p className="mt-3 text-xs text-apagado">
          Conta como volta: {r.contar.map((c) => NOME_VOLTA[c] ?? c).join(", ")}. Aviso ao tech lead e ao gestor a partir de {r.avisarEm} voltas.
          Mede a entrega, não a pessoa: uma tarefa que volta muito costuma ter escopo grande, critério de aceite vago ou falta de apoio.
        </p>
      </Cartao>
    </>
  );
}
