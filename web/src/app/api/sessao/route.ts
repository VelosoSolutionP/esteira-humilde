import { NextResponse, type NextRequest } from "next/server";
import { API, COOKIE_REFRESH, apagarTokens, gravarTokens, type Tokens } from "@/lib/sessao";

export async function POST(req: NextRequest): Promise<NextResponse> {
  const corpo = await req.text();
  const r = await fetch(`${API}/api/v1/auth/entrar`, {
    method: "POST",
    headers: { "content-type": "application/json", "x-forwarded-for": req.headers.get("x-forwarded-for") ?? "" },
    body: corpo,
    cache: "no-store",
  });
  if (!r.ok) {
    const erro = (await r.json().catch(() => null)) as { title?: string } | null;
    return NextResponse.json({ erro: erro?.title ?? "Não foi possível entrar." }, { status: r.status });
  }
  const t = (await r.json()) as Tokens;
  const res = NextResponse.json({ usuario: t.usuario });
  gravarTokens(req, res, t);
  return res;
}

export async function DELETE(req: NextRequest): Promise<NextResponse> {
  const refresh = req.cookies.get(COOKIE_REFRESH)?.value;
  if (refresh) {
    await fetch(`${API}/api/v1/auth/sair`, {
      method: "POST",
      headers: { "content-type": "application/json" },
      body: JSON.stringify({ refreshToken: refresh }),
    }).catch(() => undefined);
  }
  const res = NextResponse.json({ ok: true });
  apagarTokens(res);
  return res;
}
