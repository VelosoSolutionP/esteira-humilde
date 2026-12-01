import { NextResponse, type NextRequest } from "next/server";

/** Só confere se há sessão; quem valida token e permissão é a API. */
export function middleware(req: NextRequest): NextResponse {
  const { pathname } = req.nextUrl;
  const publico = pathname === "/entrar" || pathname.startsWith("/api/");
  const temSessao = req.cookies.has("pe_rt");
  if (!temSessao && !publico) {
    const url = req.nextUrl.clone();
    url.pathname = "/entrar";
    url.search = "";
    return NextResponse.redirect(url);
  }
  if (temSessao && pathname === "/entrar") {
    const url = req.nextUrl.clone();
    url.pathname = "/";
    return NextResponse.redirect(url);
  }
  return NextResponse.next();
}

export const config = { matcher: ["/((?!_next/|favicon.ico).*)"] };
