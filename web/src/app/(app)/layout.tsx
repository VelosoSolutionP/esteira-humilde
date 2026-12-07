"use client";

import Link from "next/link";
import { usePathname } from "next/navigation";
import { createContext, useContext, type ReactNode } from "react";
import { Bot, FolderGit2, Gauge, KeyRound, LogOut, Rocket, ScrollText, Server, Shield, Users } from "lucide-react";
import { cx, useDados } from "@/components/ui";
import { Marca } from "@/components/marca";

type Eu = { usuario: { id: string; nome: string; email: string; papel: string; cnpj: string }; empresa: string };

const EuContexto = createContext<Eu | null>(null);
export const useEu = () => useContext(EuContexto);

const MENU = [
  { href: "/", rotulo: "Painel", icone: Gauge },
  { href: "/seguranca", rotulo: "Segurança", icone: Shield },
  { href: "/agentes", rotulo: "Agentes e diagnóstico", icone: Server },
  { href: "/projetos", rotulo: "Repositórios e portão", icone: FolderGit2 },
  { href: "/entregas", rotulo: "Entregas", icone: Rocket, papeis: ["Dono", "TechLead", "Gestor", "Auditor"] },
  { href: "/ia", rotulo: "IA", icone: Bot, papeis: ["Dono", "TechLead", "Gestor", "Auditor"] },
  { href: "/auditoria", rotulo: "Auditoria", icone: ScrollText, papeis: ["Dono", "Auditor"] },
  { href: "/usuarios", rotulo: "Equipe", icone: Users, papeis: ["Dono"] },
  { href: "/conta", rotulo: "Minha senha", icone: KeyRound },
];

const PAPEL: Record<string, string> = { Dono: "Dono", Qa: "QA", Dev: "Desenvolvimento", Auditor: "Auditor", TechLead: "Tech lead", Gestor: "Gestor" };

export default function Shell({ children }: { children: ReactNode }) {
  const { dados: eu } = useDados<Eu>("eu");
  const rota = usePathname();

  async function sair() {
    await fetch("/api/sessao", { method: "DELETE" });
    window.location.href = "/entrar";
  }

  return (
    <EuContexto.Provider value={eu}>
      <div className="flex min-h-screen">
        <aside className="sticky top-0 hidden h-screen w-64 shrink-0 flex-col border-r border-borda bg-painel p-4 md:flex">
          <Marca />
          <nav className="mt-8 flex-1 space-y-1">
            {MENU.filter((m) => !m.papeis || (eu && m.papeis.includes(eu.usuario.papel))).map((m) => {
              const ativo = m.href === "/" ? rota === "/" : rota.startsWith(m.href);
              const Icone = m.icone;
              return (
                <Link
                  key={m.href}
                  href={m.href}
                  className={cx(
                    "flex items-center gap-2.5 rounded-lg px-3 py-2 text-sm transition",
                    ativo ? "bg-roxo/25 text-prata" : "text-apagado hover:bg-painel-2 hover:text-prata",
                  )}
                >
                  <Icone size={16} className={ativo ? "text-laranja" : ""} />
                  {m.rotulo}
                </Link>
              );
            })}
          </nav>
          {eu && (
            <div className="border-t border-borda pt-4 text-sm">
              <div className="font-medium">{eu.usuario.nome}</div>
              <div className="text-xs text-apagado">{PAPEL[eu.usuario.papel] ?? eu.usuario.papel} · {eu.empresa}</div>
              <button onClick={sair} className="mt-3 flex items-center gap-1.5 text-xs text-apagado hover:text-laranja">
                <LogOut size={14} /> Sair
              </button>
            </div>
          )}
        </aside>
        <div className="flex-1">
          <div className="flex items-center justify-between border-b border-borda bg-painel p-3 md:hidden">
            <Marca />
            <button onClick={sair} className="text-xs text-apagado">Sair</button>
          </div>
          <nav className="flex gap-1 overflow-x-auto border-b border-borda bg-painel px-2 py-1 md:hidden">
            {MENU.filter((m) => !m.papeis || (eu && m.papeis.includes(eu.usuario.papel))).map((m) => (
              <Link key={m.href} href={m.href} className="whitespace-nowrap rounded px-2 py-1 text-xs text-apagado">{m.rotulo}</Link>
            ))}
          </nav>
          <main className="mx-auto max-w-6xl p-6">{children}</main>
        </div>
      </div>
    </EuContexto.Provider>
  );
}
