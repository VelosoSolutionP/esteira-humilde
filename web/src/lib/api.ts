"use client";

export class ErroApi extends Error {
  constructor(public status: number, mensagem: string) {
    super(mensagem);
  }
}

/** Chama a API pela ponte do Next (/api/pe). O token fica em cookie httpOnly. */
export async function api<T = unknown>(caminho: string, opcoes: { metodo?: string; corpo?: unknown } = {}): Promise<T> {
  const r = await fetch(`/api/pe/${caminho.replace(/^\//, "")}`, {
    method: opcoes.metodo ?? (opcoes.corpo === undefined ? "GET" : "POST"),
    headers: opcoes.corpo === undefined ? undefined : { "content-type": "application/json" },
    body: opcoes.corpo === undefined ? undefined : JSON.stringify(opcoes.corpo),
    cache: "no-store",
  });
  if (r.status === 401) {
    window.location.href = "/entrar";
    throw new ErroApi(401, "Sessão encerrada.");
  }
  if (!r.ok) {
    const e = (await r.json().catch(() => null)) as { title?: string } | null;
    throw new ErroApi(r.status, e?.title ?? `Erro ${r.status}`);
  }
  return (r.status === 204 ? undefined : await r.json()) as T;
}
