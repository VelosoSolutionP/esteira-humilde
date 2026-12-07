"use client";

import { useState } from "react";
import { Plus } from "lucide-react";
import { api } from "@/lib/api";
import { Aviso, Botao, Campo, Cartao, Escolha, Tabela, Titulo, dataHora, useAcao, useDados } from "@/components/ui";

type Usuario = { id: string; nome: string; email: string; papel: string; ativo: boolean; criadoEm: string };
const PAPEIS: [string, string][] = [["Qa", "QA"], ["Dev", "Desenvolvimento"], ["TechLead", "Tech lead"], ["Gestor", "Gestor"], ["Auditor", "Auditor"], ["Dono", "Dono"]];

export default function Usuarios() {
  const { dados, recarregar } = useDados<Usuario[]>("usuarios");
  const acao = useAcao(recarregar);
  const [aberto, setAberto] = useState(false);
  const [f, setF] = useState({ nome: "", email: "", senha: "", papel: "Qa" });
  return (
    <>
      <Titulo sub="Quem faz o quê: QA registra e publica, Dev marca corrigido, Auditor lê a auditoria, Dono aprova exceção e liga o portão."
        acoes={<Botao onClick={() => setAberto((v) => !v)}><Plus size={16} /> Pessoa</Botao>}>Equipe</Titulo>
      <Aviso erro={acao.erro} aviso={acao.aviso} />
      {aberto && (
        <Cartao className="mb-6" titulo="Nova pessoa">
          <div className="grid gap-4 md:grid-cols-4">
            <Campo rotulo="Nome" value={f.nome} onChange={(e) => setF({ ...f, nome: e.target.value })} />
            <Campo rotulo="E-mail" type="email" value={f.email} onChange={(e) => setF({ ...f, email: e.target.value })} />
            <Campo rotulo="Senha inicial (10+)" type="password" value={f.senha} onChange={(e) => setF({ ...f, senha: e.target.value })} autoComplete="new-password" />
            <Escolha rotulo="Papel" valor={f.papel} mudar={(v) => setF({ ...f, papel: v })} opcoes={PAPEIS} />
          </div>
          <Botao className="mt-4" disabled={acao.ocupado} onClick={() => acao.executar(async () => {
            await api("usuarios", { corpo: f });
            setF({ nome: "", email: "", senha: "", papel: "Qa" });
            setAberto(false);
          }, () => "Pessoa criada.")}>Criar</Botao>
        </Cartao>
      )}
      <Tabela cabecalho={["Nome", "E-mail", "Papel", "Desde", ""]} vazio={dados?.length === 0}>
        {dados?.map((u) => (
          <tr key={u.id} className={u.ativo ? "" : "opacity-50"}>
            <td className="px-3 py-2">{u.nome}</td>
            <td className="px-3 py-2 text-apagado">{u.email}</td>
            <td className="px-3 py-2">{PAPEIS.find((p) => p[0] === u.papel)?.[1] ?? u.papel}</td>
            <td className="px-3 py-2 text-apagado">{dataHora(u.criadoEm)}</td>
            <td className="px-3 py-2 text-right">
              <Botao variante={u.ativo ? "perigo" : "secundario"} disabled={acao.ocupado}
                onClick={() => acao.executar(() => api(`usuarios/${u.id}/ativo/${!u.ativo}`, { metodo: "POST" }), () => (u.ativo ? "Acesso desativado." : "Acesso reativado."))}>
                {u.ativo ? "Desativar" : "Reativar"}
              </Botao>
            </td>
          </tr>
        ))}
      </Tabela>
    </>
  );
}
