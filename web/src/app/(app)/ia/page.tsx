"use client";

import { useState } from "react";
import { LifeBuoy } from "lucide-react";
import { Aviso, Botao, Campo, Cartao, Escolha, Numero, Selo, Tabela, Titulo, dataHora, useAcao, useDados } from "@/components/ui";
import { api } from "@/lib/api";
import { useEu } from "../layout";

type Totais = {
  sessoes: number; devs: number; custoUsd: number; horas: number; notaPrompt: number | null; cachePct: number | null;
  custoPorTarefaMediana: number | null; tarefasComIa: number; sessoesSemTarefa: number;
};
type Recomendacao = { prioridade: string; tipo: string; titulo: string; porque: string; acao: string };
type Tarefa = {
  repositorio: string | null; tarefa: string; dev: string | null; sessoes: number; horas: number; custoUsd: number;
  notaPrompt: number | null; correcoes: number; voltas: number; situacao: string | null; precisaAjuda: boolean;
};
type Dev = {
  dev: string; sessoes: number; tarefas: number; horas: number; custoUsd: number; custoProjetado30Dias: number; notaPrompt: number | null;
  correcoesPorSessao: number; subagentes: number; skills: number; sessoesComPlano: number; cachePct: number | null; tarefasQueVoltaram: number;
};
type Modelo = { modelo: string; sessoes: number; custoUsd: number };
type Governanca = {
  repositorio: string; instrucoes: boolean; arquivosDeInstrucao: string[]; skills: number; subagentes: number; comandos: number;
  hooks: boolean; mcp: boolean; nota: number; sessoes: number;
};
type Resumo = {
  desde: string; dias: number; totais: Totais; recomendacoes: Recomendacao[]; tarefas: Tarefa[]; devs: Dev[]; modelos: Modelo[];
  governanca: Governanca[]; cobranca: string | null; planoMensalUsdPorDev: number | null;
};
type Chave = { id: string; dev: string; criadaEm: string; usadaEm: string | null; revogada: boolean };

const usd = (v: number | null | undefined) =>
  v == null ? "—" : `US$\u00a0${v.toLocaleString("pt-BR", { minimumFractionDigits: 2, maximumFractionDigits: 2 })}`;
const num = (v: number | null | undefined, sufixo = "") => (v == null ? "—" : `${v.toLocaleString("pt-BR", { maximumFractionDigits: 1 })}${sufixo}`);

const PRIORIDADE: Record<string, string> = { Alta: "Alta", Media: "Media", Baixa: "Baixa" };

function NotaPrompt({ v }: { v: number | null }) {
  if (v == null) return <span className="text-apagado">—</span>;
  const tom = v >= 75 ? "text-ok" : v >= 60 ? "text-medio" : "text-critico";
  const rotulo = v >= 75 ? "boa" : v >= 60 ? "média" : "fraca";
  return <span className={`tabular-nums ${tom}`}>{v} <span className="text-xs">({rotulo})</span></span>;
}

const sim = (b: boolean) => (b ? <span className="text-ok">sim</span> : <span className="text-critico">não</span>);

function Chaves() {
  const { dados, recarregar } = useDados<Chave[]>("ia/chaves");
  const acao = useAcao(recarregar);
  const [dev, setDev] = useState("");
  const [nova, setNova] = useState<{ dev: string; chave: string } | null>(null);
  const painel = typeof window !== "undefined" ? window.location.origin : "https://seu-painel";

  return (
    <Cartao className="mt-6" titulo="Chaves dos devs (para medir)">
      <Aviso erro={acao.erro} aviso={acao.aviso} />
      <p className="mb-3 text-sm text-apagado">
        Cada dev recebe uma chave. O gancho <code className="text-prata">pe-ia.py</code> roda na máquina dele no fim de cada sessão e manda
        só números (tokens, tempo, branch, contagens). O texto dos prompts e o código não saem da máquina.
      </p>
      <form className="flex flex-wrap items-end gap-3" onSubmit={(e) => {
        e.preventDefault();
        void acao.executar(() => api<{ dev: string; chave: string }>("ia/chaves", { metodo: "POST", corpo: { dev } }), (r) => {
          setNova(r); setDev(""); return undefined;
        });
      }}>
        <Campo rotulo="Login do dev (o mesmo da branch)" value={dev} onChange={(e) => setDev(e.target.value)} placeholder="fabiano.veloso" className="w-72" />
        <Botao disabled={acao.ocupado || !dev.trim()}>Gerar chave</Botao>
      </form>

      {nova && (
        <div className="mt-4 rounded-lg border border-laranja/40 bg-laranja/5 p-4 text-sm">
          <p className="font-medium text-laranja">Chave de {nova.dev}: copie agora, ela não aparece de novo.</p>
          <pre className="mt-2 overflow-x-auto rounded bg-fundo p-3 text-xs text-prata">{`# na máquina do dev
mkdir -p ~/.config/pe-ia ~/.pe-ia
curl -fsSL https://raw.githubusercontent.com/VelosoSolutionP/esteira-humilde/main/instalador/ia/pe-ia.py -o ~/.pe-ia/pe-ia.py
cat > ~/.config/pe-ia/config <<'FIM'
PE_PAINEL=${painel}
PE_IA_CHAVE=${nova.chave}
FIM
chmod 600 ~/.config/pe-ia/config

# Claude Code: em ~/.claude/settings.json
"hooks": { "SessionEnd": [ { "hooks": [ { "type": "command", "command": "python3 ~/.pe-ia/pe-ia.py claude-code" } ] } ] }

# sessões antigas (últimos 30 dias)
python3 ~/.pe-ia/pe-ia.py importar

# Copilot, Cursor, ChatGPT: registrar ao fim da tarefa
python3 ~/.pe-ia/pe-ia.py registrar --ferramenta copilot --minutos 40`}</pre>
          <Botao variante="fantasma" className="mt-2" onClick={() => setNova(null)}>Pronto, copiei</Botao>
        </div>
      )}

      {dados && dados.length > 0 && (
        <div className="mt-4">
          <Tabela cabecalho={["Dev", "Criada", "Última sessão", "Situação", ""]}>
            {dados.map((c) => (
              <tr key={c.id}>
                <td className="px-4 py-2">{c.dev}</td>
                <td className="px-4 py-2 text-apagado">{dataHora(c.criadaEm)}</td>
                <td className="px-4 py-2 text-apagado">{c.usadaEm ? dataHora(c.usadaEm) : "nunca usou"}</td>
                <td className="px-4 py-2">{c.revogada ? <Selo valor="Revogado" /> : <span className="text-ok">ativa</span>}</td>
                <td className="px-4 py-2 text-right">
                  {!c.revogada && (
                    <Botao variante="fantasma" disabled={acao.ocupado}
                      onClick={() => void acao.executar(() => api(`ia/chaves/${c.id}`, { metodo: "DELETE" }), () => `Chave de ${c.dev} revogada.`)}>
                      Revogar
                    </Botao>
                  )}
                </td>
              </tr>
            ))}
          </Tabela>
        </div>
      )}
    </Cartao>
  );
}

export default function IaPagina() {
  const eu = useEu();
  const [dias, setDias] = useState("30");
  const { dados: r, erro } = useDados<Resumo>(`ia?dias=${dias}`);
  const cuidaDeChave = eu && ["Dono", "TechLead", "Gestor"].includes(eu.usuario.papel);
  if (erro) return <p className="text-critico">{erro}</p>;
  if (!r) return <p className="text-apagado">Carregando…</p>;
  const t = r.totais;
  const maiorModelo = Math.max(0, ...r.modelos.map((m) => m.custoUsd));

  return (
    <>
      <Titulo
        sub="Quanto a IA custa e quanto tempo ocupa em cada tarefa, como o time pede, o que orienta a IA em cada repositório e o que fazer para ela render mais. Sem trocar de IA."
        acoes={<Escolha rotulo="Período" valor={dias} mudar={setDias} opcoes={[["30", "30 dias"], ["90", "90 dias"], ["180", "180 dias"]]} />}>
        IA
      </Titulo>

      <div className="grid grid-cols-2 gap-4 lg:grid-cols-3 2xl:grid-cols-6">
        <Numero valor={usd(t.custoUsd)} rotulo="custo equivalente de API" />
        <Numero valor={num(t.horas, " h")} rotulo="tempo ativo com IA" />
        <Numero valor={t.sessoes} rotulo={`sessões de ${t.devs} dev(s)`} />
        <Numero valor={usd(t.custoPorTarefaMediana)} rotulo="custo mediano por tarefa" />
        <Numero valor={<NotaPrompt v={t.notaPrompt} />} rotulo="nota média do jeito de pedir" />
        <Numero valor={num(t.cachePct, "%")} rotulo="entrada lida do cache" />
      </div>
      <p className="mt-2 text-xs text-apagado">
        Custo calculado pela tabela de preços da API (Claude) a partir dos tokens; se a empresa paga por assinatura, é o equivalente, não a fatura.
        {t.sessoesSemTarefa > 0 && ` ${t.sessoesSemTarefa} sessão(ões) fora de branch de tarefa (dev, main ou nome fora do padrão).`}
      </p>

      <Cartao className="mt-6" titulo={`O que fazer (${r.recomendacoes.length})`}>
        <ul className="space-y-3">
          {r.recomendacoes.map((x, i) => (
            <li key={i} className="rounded-lg border border-borda p-3">
              <div className="flex flex-wrap items-center gap-2">
                <Selo valor={PRIORIDADE[x.prioridade]} />
                <span className="rounded-full border border-borda px-2 py-0.5 text-xs text-apagado">{x.tipo}</span>
                <span className="font-medium">{x.titulo}</span>
              </div>
              <p className="mt-1 text-sm text-apagado">{x.porque}</p>
              <p className="mt-1 text-sm"><span className="text-apagado">Ação: </span>{x.acao}</p>
            </li>
          ))}
        </ul>
      </Cartao>

      <Cartao className="mt-6" titulo="Por tarefa (da branch tipo/dev/tarefa)">
        <Tabela vazio={r.tarefas.length === 0}
          cabecalho={["Tarefa", "Dev", "Sessões", "Tempo IA", "Custo", "Jeito de pedir", "Correções", "Voltas", "Situação"]}>
          {r.tarefas.map((x) => (
            <tr key={`${x.repositorio}-${x.tarefa}`}>
              <td className="px-4 py-2">
                <div className="flex items-center gap-1.5 font-medium">
                  {x.precisaAjuda && <LifeBuoy size={14} className="text-critico" aria-label="precisa de ajuda" />}
                  {x.tarefa}
                </div>
                <div className="text-xs text-apagado">{x.repositorio ?? "—"}</div>
              </td>
              <td className="px-4 py-2">{x.dev ?? "—"}</td>
              <td className="px-4 py-2 tabular-nums">{x.sessoes}</td>
              <td className="px-4 py-2 tabular-nums">{num(x.horas, " h")}</td>
              <td className="whitespace-nowrap px-4 py-2 tabular-nums">{usd(x.custoUsd)}</td>
              <td className="px-4 py-2"><NotaPrompt v={x.notaPrompt} /></td>
              <td className="px-4 py-2 tabular-nums">{x.correcoes}</td>
              <td className={`px-4 py-2 tabular-nums ${x.voltas > 0 ? "text-alto" : ""}`}>{x.voltas}</td>
              <td className="px-4 py-2 text-apagado">{x.situacao ?? "fora da esteira"}</td>
            </tr>
          ))}
        </Tabela>
      </Cartao>

      <Cartao className="mt-6" titulo="Por dev">
        <Tabela vazio={r.devs.length === 0}
          cabecalho={["Dev", "Sessões", "Tarefas", "Tempo IA", "Custo", "Projeção 30 dias", "Jeito de pedir", "Correções/sessão", "Plano · subagentes · skills", "Cache"]}>
          {r.devs.map((d) => (
            <tr key={d.dev}>
              <td className="px-4 py-2 font-medium">{d.dev}</td>
              <td className="px-4 py-2 tabular-nums">{d.sessoes}</td>
              <td className="px-4 py-2 tabular-nums">{d.tarefas}{d.tarefasQueVoltaram > 0 && <span className="text-xs text-alto"> ({d.tarefasQueVoltaram} voltou)</span>}</td>
              <td className="px-4 py-2 tabular-nums">{num(d.horas, " h")}</td>
              <td className="whitespace-nowrap px-4 py-2 tabular-nums">{usd(d.custoUsd)}</td>
              <td className="whitespace-nowrap px-4 py-2 tabular-nums">
                {usd(d.custoProjetado30Dias)}
                {r.planoMensalUsdPorDev != null && <div className="text-xs text-apagado">plano {usd(r.planoMensalUsdPorDev)}</div>}
              </td>
              <td className="px-4 py-2"><NotaPrompt v={d.notaPrompt} /></td>
              <td className="px-4 py-2 tabular-nums">{num(d.correcoesPorSessao)}</td>
              <td className="px-4 py-2 tabular-nums">{d.sessoesComPlano} · {d.subagentes} · {d.skills}</td>
              <td className="px-4 py-2 tabular-nums">{num(d.cachePct, "%")}</td>
            </tr>
          ))}
        </Tabela>
      </Cartao>

      <div className="mt-6 grid grid-cols-1 gap-4">
        <Cartao titulo="Custo por modelo">
          {r.modelos.length === 0 ? <p className="text-sm text-apagado">Sem sessões no período.</p> : (
            <ul className="max-w-2xl space-y-3">
              {r.modelos.map((m) => (
                <li key={m.modelo}>
                  <div className="flex justify-between text-sm">
                    <span>{m.modelo}</span>
                    <span className="tabular-nums">{usd(m.custoUsd)} <span className="text-xs text-apagado">· {m.sessoes} sessão(ões)</span></span>
                  </div>
                  <div className="mt-1 h-2 w-full rounded-sm bg-borda/40">
                    <div className="h-2 rounded-sm bg-[#9d6cf0]" style={{ width: `${maiorModelo > 0 ? Math.max(1, (m.custoUsd / maiorModelo) * 100) : 0}%` }} />
                  </div>
                </li>
              ))}
            </ul>
          )}
        </Cartao>

        <Cartao titulo="Governança: o que orienta a IA em cada repositório">
          <Tabela vazio={r.governanca.length === 0}
            cabecalho={["Repositório", "Sessões", "Instruções", "Skills", "Subagentes", "Comandos", "Ganchos", "MCP", "Nota"]}>
            {r.governanca.map((g) => (
              <tr key={g.repositorio}>
                <td className="px-4 py-2">
                  {g.repositorio}
                  {g.arquivosDeInstrucao.length > 0 && <div className="text-xs text-apagado">{g.arquivosDeInstrucao.join(", ")}</div>}
                </td>
                <td className="px-4 py-2 tabular-nums">{g.sessoes}</td>
                <td className="px-4 py-2">{sim(g.instrucoes)}</td>
                <td className="px-4 py-2 tabular-nums">{g.skills}</td>
                <td className="px-4 py-2 tabular-nums">{g.subagentes}</td>
                <td className="px-4 py-2 tabular-nums">{g.comandos}</td>
                <td className="px-4 py-2">{sim(g.hooks)}</td>
                <td className="px-4 py-2">{sim(g.mcp)}</td>
                <td className="px-4 py-2 tabular-nums">{g.nota}/5</td>
              </tr>
            ))}
          </Tabela>
          <p className="mt-3 text-xs text-apagado">
            Lido pelo agente no GitHub (só o nome dos arquivos): CLAUDE.md, AGENTS.md, .github/copilot-instructions.md, .cursor/rules,
            .claude/skills, .claude/agents, .claude/commands, .claude/settings.json e .mcp.json.
          </p>
        </Cartao>
      </div>

      {cuidaDeChave && <Chaves />}
    </>
  );
}
