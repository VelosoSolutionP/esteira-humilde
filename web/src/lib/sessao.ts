import type { NextRequest, NextResponse } from "next/server";

/** Endereço da API visto pelo servidor do Next (nunca exposto ao navegador). */
export const API = (process.env.API_INTERNAL_URL ?? "http://127.0.0.1:8130").replace(/\/$/, "");

export const COOKIE_ACESSO = "pe_at";
export const COOKIE_REFRESH = "pe_rt";

export type Tokens = {
  acessoToken: string;
  acessoExpiraEm: string;
  refreshToken: string;
  usuario: { id: string; nome: string; email: string; papel: string; cnpj: string; empresa: string };
};

function seguro(req: NextRequest): boolean {
  return req.nextUrl.protocol === "https:" || req.headers.get("x-forwarded-proto") === "https";
}

/** Tokens só em cookie httpOnly: o JavaScript da página nunca vê o token. */
export function gravarTokens(req: NextRequest, res: NextResponse, t: Tokens): void {
  const base = { httpOnly: true, sameSite: "strict" as const, secure: seguro(req), path: "/" };
  res.cookies.set(COOKIE_ACESSO, t.acessoToken, { ...base, expires: new Date(t.acessoExpiraEm) });
  res.cookies.set(COOKIE_REFRESH, t.refreshToken, { ...base, maxAge: 60 * 60 * 24 * 7 });
}

export function apagarTokens(res: NextResponse): void {
  res.cookies.delete(COOKIE_ACESSO);
  res.cookies.delete(COOKIE_REFRESH);
}

export async function renovar(refresh: string): Promise<Tokens | null> {
  const r = await fetch(`${API}/api/v1/auth/renovar`, {
    method: "POST",
    headers: { "content-type": "application/json" },
    body: JSON.stringify({ refreshToken: refresh }),
    cache: "no-store",
  });
  return r.ok ? ((await r.json()) as Tokens) : null;
}
