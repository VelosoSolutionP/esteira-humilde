"use client";

import { useState, type FormEvent } from "react";
import { Botao, Campo } from "@/components/ui";
import { Marca } from "@/components/marca";

export default function Entrar() {
  const [cnpj, setCnpj] = useState("");
  const [email, setEmail] = useState("");
  const [senha, setSenha] = useState("");
  const [erro, setErro] = useState<string | null>(null);
  const [ocupado, setOcupado] = useState(false);

  async function enviar(e: FormEvent) {
    e.preventDefault();
    setOcupado(true);
    setErro(null);
    const r = await fetch("/api/sessao", {
      method: "POST",
      headers: { "content-type": "application/json" },
      body: JSON.stringify({ cnpj, email, senha }),
    });
    if (r.ok) {
      window.location.href = "/";
      return;
    }
    const d = (await r.json().catch(() => null)) as { erro?: string } | null;
    setErro(d?.erro ?? "Não foi possível entrar.");
    setOcupado(false);
  }

  return (
    <main className="grid min-h-screen place-items-center bg-[radial-gradient(ellipse_at_top,_#2a1748_0%,_#0f0d14_60%)] p-6">
      <form onSubmit={enviar} className="w-full max-w-sm space-y-4 rounded-2xl border border-borda bg-painel/90 p-8 shadow-2xl">
        <Marca grande />
        <p className="text-sm text-apagado">Qualidade e segurança antes da entrega. Só entra o que passa.</p>
        <Campo rotulo="CNPJ da empresa" value={cnpj} onChange={(e) => setCnpj(e.target.value)} inputMode="numeric" required autoFocus />
        <Campo rotulo="E-mail" type="email" value={email} onChange={(e) => setEmail(e.target.value)} required autoComplete="username" />
        <Campo rotulo="Senha" type="password" value={senha} onChange={(e) => setSenha(e.target.value)} required autoComplete="current-password" />
        {erro && <p className="text-sm text-critico">{erro}</p>}
        <Botao type="submit" disabled={ocupado} className="w-full justify-center py-2">
          {ocupado ? "Entrando…" : "Entrar"}
        </Botao>
      </form>
    </main>
  );
}
