"use client";

import Link from "next/link";
import { useState } from "react";
import { Copy, Lock, Radar, ShieldCheck } from "lucide-react";
import { api } from "@/lib/api";
import { Aviso, Botao, Campo, Cartao, Nota, Selo, Tabela, Titulo, dataHora, useAcao, useDados } from "@/components/ui";
import { useEu } from "../layout";

type Agente = {
  id: string; nome: string; host: string; versao: string; criadoEm: string; ultimaDescoberta: string | null;
  descobrirAgora: boolean; revogado: boolean; vistoEm: string | null; online: boolean;
  ultima: null | { id: string; nota: number; criticos: number; altos: number; medios: number; baixos: number; recebidaEm: string };
};
type Convite = { id: string; token: string; expiraEm: string; painel: string };

const PROTECOES = [
  ["Não abre porta", "O agente chama o painel de dentro para fora. Não há serviço novo para atacar no seu servidor."],
  ["Só lê", "/etc, /proc e os repositórios entram em modo somente leitura. Nada é alterado nesta fase."],
  ["Não toca no socket do Docker", "Quem fala com o socket é root na máquina. Um proxy no meio libera só leitura de containers."],
  ["Sem root e sem privilégio", "Usuário sem privilégio, nenhuma capability do kernel, raiz do container somente leitura."],
  ["Segredo não sai", "Do código vai o trecho mascarado; das variáveis de ambiente, só o nome. Tokens do GitHub/GitLab/Azure DevOps ficam no servidor."],
  ["Convite de uso único", "Vale 24 horas e uma instalação. O agente troca por uma credencial própria, guardada só como hash aqui."],
];

export default function AgentesPagina() {
  const eu = useEu();
  const dono = eu?.usuario.papel === "Dono";
  const { dados, recarregar } = useDados<Agente[]>("agentes");
  const acao = useAcao(recarregar);
  const [nomeNovo, setNomeNovo] = useState("");
  const [convite, setConvite] = useState<Convite | null>(null);

  const comando = convite
    ? `cd instalador && ./instalar.sh ${convite.painel} ${convite.token}`
    : "";

  return (
    <>
      <Titulo sub="O agente roda na sua infraestrutura, descobre o que existe e o painel diz o que é risco, por quê e como corrigir.">
        Agentes e diagnóstico
      </Titulo>
      <Aviso erro={acao.erro} aviso={acao.aviso} />

      {dono && (
        <Cartao titulo="Instalar um agente" className="mb-6">
          {!convite ? (
            <div className="flex flex-wrap items-end gap-3">
              <Campo rotulo="Nome do servidor" value={nomeNovo} onChange={(e) => setNomeNovo(e.target.value)} placeholder="ex.: vps-producao" className="w-72" />
              <Botao disabled={acao.ocupado || !nomeNovo.trim()} onClick={() => acao.executar(async () => {
                setConvite(await api<Convite>("agentes/matriculas", { corpo: { nome: nomeNovo } }));
                setNomeNovo("");
              })}>Gerar convite</Botao>
            </div>
          ) : (
            <div className="space-y-3 text-sm">
              <p>
                Rode no servidor, na pasta do pacote do agente. O convite vale <b>uma vez</b>, até {dataHora(convite.expiraEm)}, e
                <b> não aparece de novo</b>: se perder, gere outro.
              </p>
              <div className="flex items-center gap-2 rounded-lg border border-borda bg-fundo p-3 font-mono text-xs">
                <span className="flex-1 break-all">{comando}</span>
                <Botao variante="fantasma" onClick={() => navigator.clipboard.writeText(comando)}><Copy size={14} /> Copiar</Botao>
              </div>
              <Botao variante="fantasma" onClick={() => { setConvite(null); void recarregar(); }}>Pronto</Botao>
            </div>
          )}
        </Cartao>
      )}

      <Tabela cabecalho={["Agente", "Situação", "Nota", "Crít.", "Altas", "Médias", "Última descoberta", ""]} vazio={dados?.length === 0}>
        {dados?.map((a) => (
          <tr key={a.id} className={a.revogado ? "opacity-50" : ""}>
            <td className="px-3 py-2">
              <Link href={`/agentes/${a.id}`} className="font-medium hover:text-laranja">{a.nome}</Link>
              <div className="text-xs text-apagado">{a.host} · v{a.versao}</div>
            </td>
            <td className="px-3 py-2">
              <Selo valor={a.revogado ? "Revogado" : a.online ? "Online" : "Offline"} />
              {a.descobrirAgora && !a.revogado && <div className="mt-1 text-xs text-laranja">descoberta pedida</div>}
              {!a.online && !a.revogado && <div className="mt-1 text-xs text-apagado">visto {dataHora(a.vistoEm)}</div>}
            </td>
            <td className="px-3 py-2 text-lg">
              {a.ultima ? <Link href={`/descobertas/${a.ultima.id}`}><Nota valor={a.ultima.nota} /></Link> : <Nota valor={null} />}
            </td>
            <td className="px-3 py-2 tabular-nums text-critico">{a.ultima?.criticos ?? "—"}</td>
            <td className="px-3 py-2 tabular-nums text-alto">{a.ultima?.altos ?? "—"}</td>
            <td className="px-3 py-2 tabular-nums text-medio">{a.ultima?.medios ?? "—"}</td>
            <td className="px-3 py-2 text-apagado">{dataHora(a.ultima?.recebidaEm)}</td>
            <td className="px-3 py-2 text-right whitespace-nowrap">
              {!a.revogado && eu?.usuario.papel !== "Auditor" && (
                <Botao variante="fantasma" disabled={acao.ocupado || a.descobrirAgora} onClick={() => acao.executar(
                  () => api(`agentes/${a.id}/descobrir`, { corpo: {} }), () => "Pedido enviado. O agente pega na próxima batida (até 30 s).")}>
                  <Radar size={14} /> Descobrir agora
                </Botao>
              )}
              {dono && !a.revogado && (
                <Botao variante="perigo" disabled={acao.ocupado} onClick={() => {
                  if (confirm(`Revogar ${a.nome}? Ele para de falar com o painel e precisa de um convite novo.`))
                    void acao.executar(() => api(`agentes/${a.id}/revogar`, { corpo: {} }), () => "Agente revogado.");
                }}>Revogar</Botao>
              )}
            </td>
          </tr>
        ))}
      </Tabela>

      <Cartao className="mt-6" titulo={<span className="flex items-center gap-2"><ShieldCheck size={14} /> Como o agente se protege (e protege você)</span>}>
        <div className="grid gap-4 md:grid-cols-3">
          {PROTECOES.map(([t, d]) => (
            <div key={t}>
              <div className="flex items-center gap-1.5 text-sm font-medium"><Lock size={13} className="text-laranja" /> {t}</div>
              <p className="mt-1 text-xs text-apagado">{d}</p>
            </div>
          ))}
        </div>
      </Cartao>
    </>
  );
}
