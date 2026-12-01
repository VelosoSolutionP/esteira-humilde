"use client";

import { useCallback, useEffect, useState, type ReactNode, type ButtonHTMLAttributes, type InputHTMLAttributes } from "react";
import { api } from "@/lib/api";

export function cx(...c: (string | false | null | undefined)[]): string {
  return c.filter(Boolean).join(" ");
}

/** Carrega dados da API e expõe recarregar(). */
export function useDados<T>(caminho: string | null) {
  const [dados, setDados] = useState<T | null>(null);
  const [erro, setErro] = useState<string | null>(null);
  const [carregando, setCarregando] = useState(true);
  const recarregar = useCallback(async () => {
    if (!caminho) return;
    setCarregando(true);
    try {
      setDados(await api<T>(caminho));
      setErro(null);
    } catch (e) {
      setErro((e as Error).message);
    } finally {
      setCarregando(false);
    }
  }, [caminho]);
  useEffect(() => {
    void recarregar();
  }, [recarregar]);
  return { dados, erro, carregando, recarregar };
}

/** Executa uma ação, mostra a mensagem de erro da API e recarrega. */
export function useAcao(depois?: () => unknown) {
  const [ocupado, setOcupado] = useState(false);
  const [erro, setErro] = useState<string | null>(null);
  const [aviso, setAviso] = useState<string | null>(null);
  const executar = useCallback(
    async <T,>(fn: () => Promise<T>, mensagemOk?: (r: T) => string | undefined) => {
      setOcupado(true);
      setErro(null);
      setAviso(null);
      try {
        const r = await fn();
        const m = mensagemOk?.(r);
        if (m) setAviso(m);
        await depois?.();
        return r;
      } catch (e) {
        setErro((e as Error).message);
        return undefined;
      } finally {
        setOcupado(false);
      }
    },
    [depois],
  );
  return { ocupado, erro, aviso, executar, limpar: () => (setErro(null), setAviso(null)) };
}

export function Titulo({ children, sub, acoes }: { children: ReactNode; sub?: ReactNode; acoes?: ReactNode }) {
  return (
    <div className="mb-6 flex flex-wrap items-end justify-between gap-3">
      <div>
        <h1 className="text-2xl font-semibold tracking-tight">{children}</h1>
        {sub && <p className="mt-1 text-sm text-apagado">{sub}</p>}
      </div>
      {acoes && <div className="flex gap-2">{acoes}</div>}
    </div>
  );
}

export function Cartao({ children, className, titulo }: { children: ReactNode; className?: string; titulo?: ReactNode }) {
  return (
    <section className={cx("rounded-xl border border-borda bg-painel p-5", className)}>
      {titulo && <h2 className="mb-4 text-sm font-semibold uppercase tracking-wider text-apagado">{titulo}</h2>}
      {children}
    </section>
  );
}

export function Numero({ valor, rotulo, tom }: { valor: ReactNode; rotulo: ReactNode; tom?: "laranja" | "lilas" | "ok" | "critico" }) {
  const cor = { laranja: "text-laranja", lilas: "text-lilas", ok: "text-ok", critico: "text-critico" }[tom ?? "lilas"];
  return (
    <div className="rounded-xl border border-borda bg-painel p-5">
      <div className={cx("text-3xl font-bold tabular-nums", cor)}>{valor}</div>
      <div className="mt-1 text-sm text-apagado">{rotulo}</div>
    </div>
  );
}

type Variante = "primario" | "secundario" | "perigo" | "fantasma";
export function Botao({ variante = "primario", className, ...p }: ButtonHTMLAttributes<HTMLButtonElement> & { variante?: Variante }) {
  const v = {
    primario: "bg-laranja text-black hover:bg-laranja-escuro",
    secundario: "border border-lilas/50 text-lilas hover:bg-lilas/10",
    perigo: "border border-critico/60 text-critico hover:bg-critico/10",
    fantasma: "text-apagado hover:text-prata hover:bg-painel-2",
  }[variante];
  return (
    <button
      {...p}
      className={cx("inline-flex items-center gap-1.5 rounded-lg px-3 py-1.5 text-sm font-medium transition disabled:cursor-not-allowed disabled:opacity-40", v, className)}
    />
  );
}

export function Campo({ rotulo, className, ...p }: InputHTMLAttributes<HTMLInputElement> & { rotulo: string }) {
  return (
    <label className={cx("block text-sm", className)}>
      <span className="mb-1 block text-apagado">{rotulo}</span>
      <input {...p} className="w-full rounded-lg border border-borda bg-fundo px-3 py-2 outline-none focus:border-lilas" />
    </label>
  );
}

export function Area({ rotulo, valor, mudar }: { rotulo: string; valor: string; mudar: (v: string) => void }) {
  return (
    <label className="block text-sm">
      <span className="mb-1 block text-apagado">{rotulo}</span>
      <textarea value={valor} onChange={(e) => mudar(e.target.value)} rows={3} className="w-full rounded-lg border border-borda bg-fundo px-3 py-2 outline-none focus:border-lilas" />
    </label>
  );
}

export function Escolha<T extends string>({ rotulo, valor, mudar, opcoes }: { rotulo: string; valor: T; mudar: (v: T) => void; opcoes: [T, string][] }) {
  return (
    <label className="block text-sm">
      <span className="mb-1 block text-apagado">{rotulo}</span>
      <select value={valor} onChange={(e) => mudar(e.target.value as T)} className="w-full rounded-lg border border-borda bg-fundo px-3 py-2 outline-none focus:border-lilas">
        {opcoes.map(([v, r]) => (
          <option key={v} value={v}>{r}</option>
        ))}
      </select>
    </label>
  );
}

const TONS: Record<string, string> = {
  Critica: "bg-critico/15 text-critico border-critico/40",
  Alta: "bg-alto/15 text-alto border-alto/40",
  Media: "bg-medio/15 text-medio border-medio/40",
  Baixa: "bg-baixo/15 text-baixo border-baixo/40",
  Passou: "bg-ok/15 text-ok border-ok/40",
  Aprovado: "bg-ok/15 text-ok border-ok/40",
  Fechado: "bg-ok/15 text-ok border-ok/40",
  Concluida: "bg-ok/15 text-ok border-ok/40",
  Barrou: "bg-critico/15 text-critico border-critico/40",
  Falhou: "bg-critico/15 text-critico border-critico/40",
  Reprovado: "bg-critico/15 text-critico border-critico/40",
  Aberto: "bg-alto/15 text-alto border-alto/40",
  Rascunho: "bg-lilas/15 text-lilas border-lilas/40",
  CorrigidoPeloDev: "bg-medio/15 text-medio border-medio/40",
  Bloqueado: "bg-medio/15 text-medio border-medio/40",
  FalhaDoTeste: "bg-medio/15 text-medio border-medio/40",
  SoObservou: "bg-lilas/15 text-lilas border-lilas/40",
  Observacao: "bg-lilas/15 text-lilas border-lilas/40",
  Barrar: "bg-laranja/15 text-laranja border-laranja/40",
  Invasao: "bg-critico/10 text-critico border-critico/30",
  Queda: "bg-laranja/10 text-laranja border-laranja/30",
  Vazamento: "bg-lilas/10 text-lilas border-lilas/30",
  Perda: "bg-alto/10 text-alto border-alto/30",
  Online: "bg-ok/15 text-ok border-ok/40",
  Offline: "bg-critico/15 text-critico border-critico/40",
  Revogado: "border-borda text-apagado",
};

const NOMES: Record<string, string> = {
  Critica: "Crítica", Media: "Média", SoObservou: "Só observou", Observacao: "Observação", Concluida: "Concluída",
  CorrigidoPeloDev: "Corrigido pelo dev", FalhaDoTeste: "Falha do teste", NaoExecutado: "Não executado",
  DadoPessoalEmLog: "Dado pessoal em log", SqliteProibido: "SQLite proibido", ArquivoSensivel: "Arquivo sensível",
  Dependencia: "Dependência", EmAndamento: "Em andamento",
  Invasao: "Invasão", Queda: "Queda", Vazamento: "Vazamento", Perda: "Perda de dados",
};

export const nome = (v: string | null | undefined) => (v ? NOMES[v] ?? v : "—");

export function Selo({ valor }: { valor: string | null | undefined }) {
  if (!valor) return <span className="text-apagado">—</span>;
  return (
    <span className={cx("inline-block whitespace-nowrap rounded-full border px-2 py-0.5 text-xs font-medium", TONS[valor] ?? "border-borda text-apagado")}>
      {nome(valor)}
    </span>
  );
}

export function Aviso({ erro, aviso }: { erro?: string | null; aviso?: string | null }) {
  if (!erro && !aviso) return null;
  return (
    <div className={cx("mb-4 rounded-lg border px-4 py-2 text-sm", erro ? "border-critico/50 bg-critico/10 text-critico" : "border-ok/50 bg-ok/10 text-ok")}>
      {erro ?? aviso}
    </div>
  );
}

export function Tabela({ cabecalho, children, vazio }: { cabecalho: ReactNode[]; children: ReactNode; vazio?: boolean }) {
  return (
    <div className="overflow-x-auto rounded-xl border border-borda">
      <table className="w-full text-sm">
        <thead className="bg-painel-2 text-left text-xs uppercase tracking-wider text-apagado">
          <tr>{cabecalho.map((c, i) => <th key={i} className="px-3 py-2 font-medium">{c}</th>)}</tr>
        </thead>
        <tbody className="divide-y divide-borda bg-painel">{children}</tbody>
      </table>
      {vazio && <div className="bg-painel px-3 py-6 text-center text-sm text-apagado">Nada por aqui ainda.</div>}
    </div>
  );
}

export const dataHora = (s: string | null | undefined) =>
  s ? new Date(s).toLocaleString("pt-BR", { dateStyle: "short", timeStyle: "short", timeZone: "America/Sao_Paulo" }) : "—";

/** Nota de 0 a 100 com a cor do risco. */
export function Nota({ valor, grande }: { valor: number | null | undefined; grande?: boolean }) {
  if (valor == null) return <span className="text-apagado">—</span>;
  const cor = valor >= 80 ? "text-ok" : valor >= 50 ? "text-laranja" : "text-critico";
  return <span className={cx("font-bold tabular-nums", cor, grande ? "text-5xl" : "")}>{valor}</span>;
}
