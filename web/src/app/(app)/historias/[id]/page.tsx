"use client";

import { use, useState } from "react";
import { Check, Plus, Repeat, X, Ban } from "lucide-react";
import { api } from "@/lib/api";
import { Area, Aviso, Botao, Campo, Cartao, Escolha, Selo, Titulo, cx, dataHora, useAcao, useDados } from "@/components/ui";
import { BotoesDefeito, type Defeito } from "@/components/defeito";
import { useEu } from "../../layout";

type Execucao = { id: string; tipo: string; resultado: string; observacao: string | null; em: string };
type Caso = { id: string; titulo: string; passos: string | null; resultadoEsperado: string | null; status: string; naRegressao: boolean; execucoes: Execucao[] };
type Historia = { id: string; codigo: string; titulo: string; descricao: string | null; criteriosAceite: string | null; casos: Caso[]; defeitos: Defeito[] };

const TIPO: Record<string, string> = { Normal: "Rodada", Triagem: "Triagem", Reteste: "Reteste" };

export default function HistoriaPagina({ params }: { params: Promise<{ id: string }> }) {
  const { id } = use(params);
  const eu = useEu();
  const qa = eu && ["Dono", "Qa"].includes(eu.usuario.papel);
  const { dados: h, recarregar } = useDados<Historia>(`historias/${id}`);
  const acao = useAcao(recarregar);
  const [novoCaso, setNovoCaso] = useState(false);
  const [caso, setCaso] = useState({ titulo: "", passos: "", resultadoEsperado: "" });
  const [explorar, setExplorar] = useState(false);
  const [achado, setAchado] = useState({ titulo: "", descricao: "", severidade: "Media" });
  const [obs, setObs] = useState<Record<string, string>>({});

  if (!h) return <p className="text-apagado">Carregando…</p>;

  const rodar = (c: Caso, tipo: string, resultado: string) =>
    acao.executar(
      () => api<{ mensagem: string }>(`casos/${c.id}/execucoes`, { corpo: { tipo, resultado, observacao: obs[c.id] || null } }),
      (r) => r.mensagem,
    );

  return (
    <>
      <Titulo
        sub={h.titulo}
        acoes={qa && (
          <>
            <Botao variante="secundario" onClick={() => setExplorar((v) => !v)}>Achado da exploração</Botao>
            <Botao onClick={() => setNovoCaso((v) => !v)}><Plus size={16} /> Caso</Botao>
          </>
        )}
      >
        <span className="font-mono text-laranja">{h.codigo}</span>
      </Titulo>
      <Aviso erro={acao.erro} aviso={acao.aviso} />

      {(h.descricao || h.criteriosAceite) && (
        <div className="mb-6 grid gap-4 md:grid-cols-2">
          {h.descricao && <Cartao titulo="Descrição"><p className="whitespace-pre-wrap text-sm">{h.descricao}</p></Cartao>}
          {h.criteriosAceite && <Cartao titulo="Critérios de aceite"><p className="whitespace-pre-wrap text-sm">{h.criteriosAceite}</p></Cartao>}
        </div>
      )}

      {novoCaso && (
        <Cartao className="mb-6" titulo="Novo caso de teste">
          <Campo rotulo="Título" value={caso.titulo} onChange={(e) => setCaso({ ...caso, titulo: e.target.value })} />
          <div className="mt-4 grid gap-4 md:grid-cols-2">
            <Area rotulo="Passos" valor={caso.passos} mudar={(v) => setCaso({ ...caso, passos: v })} />
            <Area rotulo="Resultado esperado" valor={caso.resultadoEsperado} mudar={(v) => setCaso({ ...caso, resultadoEsperado: v })} />
          </div>
          <Botao className="mt-4" disabled={acao.ocupado} onClick={() => acao.executar(async () => {
            await api(`historias/${id}/casos`, { corpo: caso });
            setCaso({ titulo: "", passos: "", resultadoEsperado: "" });
            setNovoCaso(false);
          }, () => "Caso criado.")}>Criar caso</Botao>
        </Cartao>
      )}

      {explorar && (
        <Cartao className="mb-6" titulo="Achado da exploração (vira rascunho para o QA conferir)">
          <div className="grid gap-4 md:grid-cols-3">
            <Campo className="md:col-span-2" rotulo="Título" value={achado.titulo} onChange={(e) => setAchado({ ...achado, titulo: e.target.value })} />
            <Escolha rotulo="Severidade" valor={achado.severidade} mudar={(v) => setAchado({ ...achado, severidade: v })}
              opcoes={[["Critica", "Crítica"], ["Alta", "Alta"], ["Media", "Média"], ["Baixa", "Baixa"]]} />
          </div>
          <div className="mt-4"><Area rotulo="O que aconteceu" valor={achado.descricao} mudar={(v) => setAchado({ ...achado, descricao: v })} /></div>
          <Botao className="mt-4" disabled={acao.ocupado} onClick={() => acao.executar(async () => {
            await api(`historias/${id}/exploracao`, { corpo: achado });
            setAchado({ titulo: "", descricao: "", severidade: "Media" });
            setExplorar(false);
          }, () => "Rascunho criado. Confira e publique.")}>Criar rascunho</Botao>
        </Cartao>
      )}

      <h2 className="mb-3 text-sm font-semibold uppercase tracking-wider text-apagado">Casos ({h.casos.length})</h2>
      <div className="space-y-3">
        {h.casos.length === 0 && <p className="text-sm text-apagado">Nenhum caso ainda.</p>}
        {h.casos.map((c) => {
          const ultimaNormal = c.execucoes.find((e) => e.tipo === "Normal");
          const triagens = ultimaNormal ? c.execucoes.filter((e) => e.tipo === "Triagem" && e.em >= ultimaNormal.em).length : 0;
          const emTriagem = ultimaNormal?.resultado === "Falhou" && triagens < 3;
          const reteste = h.defeitos.some((d) => d.casoId === c.id && d.status === "CorrigidoPeloDev");
          const tipo = reteste ? "Reteste" : emTriagem ? "Triagem" : "Normal";
          return (
            <Cartao key={c.id}>
              <div className="flex flex-wrap items-start justify-between gap-3">
                <div>
                  <div className="flex items-center gap-2 font-medium">{c.titulo} <Selo valor={c.status} />
                    {c.naRegressao && <span className="rounded-full border border-ok/40 px-2 py-0.5 text-xs text-ok">na regressão</span>}
                  </div>
                  {c.resultadoEsperado && <p className="mt-1 text-sm text-apagado">Esperado: {c.resultadoEsperado}</p>}
                  {c.passos && <p className="mt-1 whitespace-pre-wrap text-xs text-apagado">{c.passos}</p>}
                </div>
                {qa && (
                  <div className="flex flex-col items-end gap-2">
                    <div className="text-xs text-apagado">
                      {tipo === "Triagem" ? `Triagem ${triagens + 1} de 3` : tipo === "Reteste" ? "Reteste do Defeito (precisa de 3 de 3)" : "Registrar rodada"}
                    </div>
                    <div className="flex flex-wrap justify-end gap-2">
                      <input
                        placeholder="observação / evidência"
                        value={obs[c.id] ?? ""}
                        onChange={(e) => setObs({ ...obs, [c.id]: e.target.value })}
                        className="w-48 rounded-lg border border-borda bg-fundo px-2 py-1 text-xs outline-none focus:border-lilas"
                      />
                      <Botao variante="secundario" disabled={acao.ocupado} onClick={() => rodar(c, tipo, "Passou")}><Check size={14} /> Passou</Botao>
                      <Botao variante="perigo" disabled={acao.ocupado} onClick={() => rodar(c, tipo, "Falhou")}><X size={14} /> Falhou</Botao>
                      <Botao variante="fantasma" disabled={acao.ocupado} onClick={() => rodar(c, tipo, "Bloqueado")}><Ban size={14} /> Bloqueado</Botao>
                      {c.status === "Aprovado" && !c.naRegressao && (
                        <Botao variante="secundario" disabled={acao.ocupado} onClick={() => acao.executar(() => api(`casos/${c.id}/regressao`, { metodo: "POST" }), () => "Caso promovido à regressão.")}>
                          <Repeat size={14} /> Regressão
                        </Botao>
                      )}
                    </div>
                  </div>
                )}
              </div>
              {c.execucoes.length > 0 && (
                <div className="mt-3 flex flex-wrap gap-1.5">
                  {c.execucoes.slice(0, 12).map((e) => (
                    <span key={e.id} title={`${TIPO[e.tipo]} · ${dataHora(e.em)}${e.observacao ? ` · ${e.observacao}` : ""}`}
                      className={cx("rounded border px-1.5 py-0.5 text-[11px]",
                        e.resultado === "Passou" ? "border-ok/40 text-ok" : e.resultado === "Falhou" ? "border-critico/40 text-critico" : "border-medio/40 text-medio")}>
                      {TIPO[e.tipo]} · {e.resultado}
                    </span>
                  ))}
                </div>
              )}
            </Cartao>
          );
        })}
      </div>

      <h2 className="mb-3 mt-8 text-sm font-semibold uppercase tracking-wider text-apagado">Defeitos desta história</h2>
      <div className="space-y-2">
        {h.defeitos.length === 0 && <p className="text-sm text-apagado">Nenhum.</p>}
        {h.defeitos.map((d) => (
          <Cartao key={d.id}>
            <div className="flex flex-wrap items-center justify-between gap-3">
              <div>
                <div className="flex items-center gap-2 font-medium">{d.titulo} <Selo valor={d.status} /> <Selo valor={d.severidade} /></div>
                {d.descricao && <p className="mt-1 whitespace-pre-wrap text-xs text-apagado">{d.descricao}</p>}
              </div>
              <BotoesDefeito d={d} casos={h.casos} acao={acao} />
            </div>
          </Cartao>
        ))}
      </div>
    </>
  );
}
