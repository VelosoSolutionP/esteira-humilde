import { NextResponse, type NextRequest } from "next/server";
import { API, COOKIE_ACESSO, COOKIE_REFRESH, apagarTokens, gravarTokens, renovar, type Tokens } from "@/lib/sessao";

/**
 * Ponte do navegador para a API: põe o token do cookie httpOnly no cabeçalho e,
 * se o acesso venceu, renova uma vez com o refresh token (que é trocado a cada uso).
 */
type Ctx = { params: Promise<{ caminho: string[] }> };

const SEGMENTO = /^[A-Za-z0-9_-]+$/;

async function encaminhar(req: NextRequest, ctx: Ctx): Promise<NextResponse> {
  const { caminho } = await ctx.params;
  if (!caminho.every((s) => SEGMENTO.test(s))) {
    return NextResponse.json({ title: "Caminho inválido." }, { status: 400 });
  }
  const url = `${API}/api/v1/${caminho.join("/")}${req.nextUrl.search}`;
  const corpo = req.method === "GET" || req.method === "HEAD" ? undefined : await req.text();

  const chamar = (token: string | undefined) =>
    fetch(url, {
      method: req.method,
      headers: {
        ...(corpo ? { "content-type": "application/json" } : {}),
        ...(token ? { authorization: `Bearer ${token}` } : {}),
      },
      body: corpo,
      cache: "no-store",
    });

  let r = await chamar(req.cookies.get(COOKIE_ACESSO)?.value);
  let novos: Tokens | null = null;
  if (r.status === 401) {
    const refresh = req.cookies.get(COOKIE_REFRESH)?.value;
    novos = refresh ? await renovar(refresh) : null;
    if (novos) r = await chamar(novos.acessoToken);
  }

  const texto = r.status === 204 ? null : await r.text();
  const res = new NextResponse(texto, {
    status: r.status,
    headers: { "content-type": r.headers.get("content-type") ?? "application/json" },
  });
  if (novos) gravarTokens(req, res, novos);
  else if (r.status === 401) apagarTokens(res);
  return res;
}

export const GET = encaminhar;
export const POST = encaminhar;
export const PUT = encaminhar;
export const DELETE = encaminhar;
