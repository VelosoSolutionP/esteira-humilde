"use client";

import { useState } from "react";
import { api } from "@/lib/api";
import { Aviso, Botao, Campo, Cartao, Titulo, useAcao } from "@/components/ui";

export default function Conta() {
  const acao = useAcao();
  const [atual, setAtual] = useState("");
  const [nova, setNova] = useState("");
  const [conferir, setConferir] = useState("");
  return (
    <>
      <Titulo>Minha senha</Titulo>
      <Aviso erro={acao.erro} aviso={acao.aviso} />
      <Cartao className="max-w-md">
        <div className="space-y-4">
          <Campo rotulo="Senha atual" type="password" value={atual} onChange={(e) => setAtual(e.target.value)} autoComplete="current-password" />
          <Campo rotulo="Nova senha (10+ caracteres)" type="password" value={nova} onChange={(e) => setNova(e.target.value)} autoComplete="new-password" />
          <Campo rotulo="Repita a nova senha" type="password" value={conferir} onChange={(e) => setConferir(e.target.value)} autoComplete="new-password" />
          <Botao disabled={acao.ocupado || !nova || nova !== conferir} onClick={() => acao.executar(async () => {
            await api("eu/senha", { corpo: { atual, nova } });
            setAtual(""); setNova(""); setConferir("");
          }, () => "Senha trocada.")}>Trocar senha</Botao>
          {nova && conferir && nova !== conferir && <p className="text-xs text-critico">As senhas não conferem.</p>}
        </div>
      </Cartao>
    </>
  );
}
