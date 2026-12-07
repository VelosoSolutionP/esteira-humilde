"use client";

import Link from "next/link";
import { ShieldCheck, ShieldAlert } from "lucide-react";
import { Cartao, Nota, Numero, Selo, Titulo, dataHora, nome, useDados } from "@/components/ui";
import { useEu } from "../layout";

type Contagem = { criticos: number; altos: number; medios: number; baixos: number; total: number };
type Prioridade = {
  codigo: string; titulo: string; comoCorrigir: string; porque: string; categoria: string; severidade: string;
  ativo: string; detalhe: string; novo: boolean; onde: string; descobertaId: string;
};
type Resumo = {
  piorNota: number | null; servidores: number; servidoresSemDescoberta: number; descobertaMaisAntiga: string | null;
  riscos: Contagem; novos: number; resolvidos: number;
  categorias: { categoria: string; explicacao: string; riscos: Contagem }[];
  prioridades: Prioridade[];
  codigo: { repositorios: number; segredos: number; arquivosSensiveis: number; dadosPessoaisEmLog: number; dependencias: number; outros: number; barrando: number; soObservando: number; semVerificacao: number };
  excecoes: { ativas: number; vencendoEm7Dias: number; vencidas: number; vencendo: { id: string; resumo: string; responsavel: string; chamado: string; validaAte: string }[] };
  esteira: { foraDoFluxo90Dias: number; ultimos: { repositorio: string; ambiente: string; quem: string | null; pr: number | null; quando: string }[] };
};
type Integridade = { integra: boolean; conferidas: number; quebraEm: number | null };

function Linha({ rotulo, valor, alerta }: { rotulo: string; valor: number; alerta?: boolean }) {
  return (
    <div className="flex items-center justify-between border-b border-borda py-1.5 text-sm last:border-0">
      <span className="text-apagado">{rotulo}</span>
      <span className={alerta && valor > 0 ? "font-semibold tabular-nums text-critico" : "tabular-nums"}>{valor}</span>
    </div>
  );
}

export default function SegurancaPagina() {
  const eu = useEu();
  const podeAuditar = eu && ["Dono", "Auditor"].includes(eu.usuario.papel);
  const { dados: r, erro } = useDados<Resumo>("seguranca");
  const { dados: integ } = useDados<Integridade>(podeAuditar ? "auditoria/integridade" : null);
  if (erro) return <p className="text-critico">{erro}</p>;
  if (!r) return <p className="text-apagado">Carregando…</p>;

  return (
    <>
      <Titulo sub="Tudo o que o painel sabe de segurança, num lugar só: o que está aberto agora, o que fazer primeiro e o que foi deixado passar de propósito.">
        Segurança
      </Titulo>

      <div className="grid grid-cols-2 gap-4 lg:grid-cols-5">
        <Numero valor={<Nota valor={r.piorNota} />} rotulo="pior nota entre os servidores" />
        <Numero valor={r.riscos.criticos} rotulo="riscos críticos agora" tom="critico" />
        <Numero valor={r.riscos.altos} rotulo="riscos altos agora" tom="laranja" />
        <Numero valor={r.codigo.segredos} rotulo="segredos no código" tom={r.codigo.segredos > 0 ? "critico" : "ok"} />
        <Numero valor={r.excecoes.vencendoEm7Dias} rotulo="exceções vencendo em 7 dias" tom={r.excecoes.vencendoEm7Dias > 0 ? "laranja" : "ok"} />
      </div>
      <p className="mt-2 text-xs text-apagado">
        {r.servidores} servidor(es) com agente
        {r.servidoresSemDescoberta > 0 && ` (${r.servidoresSemDescoberta} sem descoberta ainda)`}
        {r.descobertaMaisAntiga && ` · descoberta mais antiga: ${dataHora(r.descobertaMaisAntiga)}`}
        {` · desde a anterior: ${r.novos} novo(s), ${r.resolvidos} resolvido(s)`}
      </p>

      <Cartao className="mt-6" titulo={`Comece por aqui (${r.prioridades.length} de ${r.riscos.total})`}>
        {r.prioridades.length === 0 ? (
          <p className="text-sm text-apagado">Nenhum risco aberto nos servidores. {r.servidores === 0 && <Link className="text-laranja" href="/agentes">Instale um agente</Link>}</p>
        ) : (
          <ol className="space-y-3">
            {r.prioridades.map((p, i) => (
              <li key={`${p.descobertaId}-${p.codigo}-${i}`} className="rounded-lg border border-borda p-3">
                <div className="flex flex-wrap items-center gap-2">
                  <span className="w-5 text-right text-sm tabular-nums text-apagado">{i + 1}.</span>
                  <Selo valor={p.severidade} />
                  <Selo valor={p.categoria} />
                  {p.novo && <span className="rounded-full border border-laranja/40 px-2 py-0.5 text-xs text-laranja">novo</span>}
                  <span className="font-medium">{p.titulo}</span>
                </div>
                <div className="ml-7 mt-1 text-sm">
                  <span className="text-apagado">Onde: </span>
                  <Link className="hover:text-laranja" href={`/descobertas/${p.descobertaId}`}>{p.onde}</Link>
                  <span className="text-apagado"> · {p.ativo}{p.detalhe ? ` · ${p.detalhe}` : ""}</span>
                </div>
                <div className="ml-7 mt-1 text-sm"><span className="text-apagado">Como corrigir: </span>{p.comoCorrigir}</div>
                <details className="ml-7 mt-1 text-sm text-apagado">
                  <summary className="cursor-pointer hover:text-prata">Por que importa</summary>
                  <p className="mt-1">{p.porque}</p>
                </details>
              </li>
            ))}
          </ol>
        )}
      </Cartao>

      <div className="mt-6 grid grid-cols-1 gap-4 md:grid-cols-2 lg:grid-cols-4">
        {r.categorias.map((c) => (
          <div key={c.categoria} className="rounded-xl border border-borda bg-painel p-4">
            <div className="flex items-center justify-between">
              <Selo valor={c.categoria} />
              <span className="text-2xl font-bold tabular-nums">{c.riscos.total}</span>
            </div>
            <p className="mt-2 text-xs text-apagado">{c.explicacao}</p>
            <p className="mt-2 text-xs tabular-nums">
              <span className={c.riscos.criticos > 0 ? "text-critico" : "text-apagado"}>{c.riscos.criticos} {nome("Critica").toLowerCase()}(s)</span> ·{" "}
              <span className={c.riscos.altos > 0 ? "text-alto" : "text-apagado"}>{c.riscos.altos} alto(s)</span> · {c.riscos.medios} médio(s) · {c.riscos.baixos} baixo(s)
            </p>
          </div>
        ))}
      </div>

      <div className="mt-6 grid grid-cols-1 gap-4 lg:grid-cols-3">
        <Cartao titulo="Código (última verificação de cada repositório)">
          <Linha rotulo="Segredos expostos" valor={r.codigo.segredos} alerta />
          <Linha rotulo="Arquivos sensíveis versionados" valor={r.codigo.arquivosSensiveis} alerta />
          <Linha rotulo="Dado pessoal em log" valor={r.codigo.dadosPessoaisEmLog} alerta />
          <Linha rotulo="Dependências vulneráveis" valor={r.codigo.dependencias} alerta />
          <Linha rotulo="Outros (ex.: SQLite proibido)" valor={r.codigo.outros} />
          <Linha rotulo="Repositórios com o portão barrando" valor={r.codigo.barrando} />
          <Linha rotulo="Repositórios só observando" valor={r.codigo.soObservando} />
          <Linha rotulo="Repositórios sem nenhuma verificação" valor={r.codigo.semVerificacao} alerta />
          <p className="mt-3 text-xs text-apagado">Achado coberto por exceção válida não entra na conta. <Link className="text-laranja" href="/projetos">Ver repositórios</Link></p>
        </Cartao>

        <Cartao titulo="Exceções (deixado passar de propósito)">
          <Linha rotulo="Ativas" valor={r.excecoes.ativas} />
          <Linha rotulo="Vencendo em 7 dias" valor={r.excecoes.vencendoEm7Dias} alerta />
          <Linha rotulo="Vencidas (o achado volta a contar)" valor={r.excecoes.vencidas} />
          {r.excecoes.vencendo.length > 0 && (
            <ul className="mt-3 space-y-2 text-sm">
              {r.excecoes.vencendo.map((e) => (
                <li key={e.id}>
                  <div>{e.resumo}</div>
                  <div className="text-xs text-apagado">{e.responsavel} · {e.chamado} · vale até {new Date(e.validaAte + "T12:00:00").toLocaleDateString("pt-BR")}</div>
                </li>
              ))}
            </ul>
          )}
        </Cartao>

        <Cartao titulo="Esteira e auditoria">
          <Linha rotulo="Entradas fora do fluxo (90 dias)" valor={r.esteira.foraDoFluxo90Dias} alerta />
          {r.esteira.ultimos.length > 0 && (
            <ul className="mt-2 space-y-1 text-xs text-apagado">
              {r.esteira.ultimos.map((x, i) => (
                <li key={i}>{dataHora(x.quando)} · {x.repositorio} · {x.ambiente} · por {x.quem ?? "?"}{x.pr ? ` · PR #${x.pr}` : " · sem PR"}</li>
              ))}
            </ul>
          )}
          {podeAuditar && integ && (
            <div className={`mt-4 flex items-start gap-2 rounded-lg border p-3 text-sm ${integ.integra ? "border-ok/40 text-ok" : "border-critico/50 text-critico"}`}>
              {integ.integra ? <ShieldCheck size={16} className="mt-0.5 shrink-0" /> : <ShieldAlert size={16} className="mt-0.5 shrink-0" />}
              <span>
                {integ.integra
                  ? `Auditoria do painel íntegra: ${integ.conferidas} registro(s) conferido(s) pela cadeia de hash.`
                  : `Auditoria do painel adulterada: a cadeia de hash quebra no registro ${integ.quebraEm}.`}
              </span>
            </div>
          )}
          <p className="mt-3 text-xs text-apagado">Fora do fluxo = sem PR, esteira vermelha ou liberado por quem não é DevOps (registro da branch auditoria).</p>
        </Cartao>
      </div>
    </>
  );
}
