"use client";

import Link from "next/link";
import { useState } from "react";
import { Play, Plus } from "lucide-react";
import { api } from "@/lib/api";
import { Aviso, Botao, Campo, Cartao, Escolha, Selo, Tabela, Titulo, dataHora, useAcao, useDados } from "@/components/ui";
import { useEu } from "../layout";

type Projeto = {
  id: string; nome: string; descricao: string | null; caminhoRepositorio: string; modoPortao: "Observacao" | "Barrar";
  ultimaVerificacao: null | { id: string; iniciadaEm: string; status: string; portao: string | null; criticos: number; altos: number; barrariaSeAtivo: number; erro: string | null };
};

export default function Projetos() {
  const eu = useEu();
  const dono = eu?.usuario.papel === "Dono";
  const podeVerificar = eu && ["Dono", "Qa", "Dev"].includes(eu.usuario.papel);
  const { dados, recarregar } = useDados<Projeto[]>("projetos");
  const acao = useAcao(recarregar);
  const [novo, setNovo] = useState(false);
  const [nome, setNome] = useState("");
  const [caminho, setCaminho] = useState("/home/veloso/Veloso/");
  const [descricao, setDescricao] = useState("");
  const [rodando, setRodando] = useState<string | null>(null);

  async function verificar(p: Projeto) {
    setRodando(p.id);
    await acao.executar(
      () => api<{ portao: string; criticos: number; altos: number; barrariaSeAtivo: number }>(`projetos/${p.id}/verificacoes`, { metodo: "POST" }),
      (r) => `${p.nome}: portão ${r.portao}. ${r.criticos} críticos e ${r.altos} altos; ${r.barrariaSeAtivo} barrariam se o portão estivesse ligado.`,
    );
    setRodando(null);
  }

  return (
    <>
      <Titulo
        sub="Cada verificação lê o repositório sem modelo de linguagem: segredo no código, dado pessoal em log, SQLite e bibliotecas vulneráveis."
        acoes={dono && <Botao onClick={() => setNovo((v) => !v)}><Plus size={16} /> Projeto</Botao>}
      >
        Projetos e portão
      </Titulo>
      <Aviso erro={acao.erro} aviso={acao.aviso} />

      {novo && (
        <Cartao className="mb-6" titulo="Novo projeto">
          <div className="grid gap-4 md:grid-cols-3">
            <Campo rotulo="Nome" value={nome} onChange={(e) => setNome(e.target.value)} placeholder="To-No-Rango" />
            <Campo rotulo="Pasta do repositório" value={caminho} onChange={(e) => setCaminho(e.target.value)} />
            <Campo rotulo="Descrição" value={descricao} onChange={(e) => setDescricao(e.target.value)} />
          </div>
          <p className="mt-2 text-xs text-apagado">A pasta precisa estar dentro da raiz liberada para leitura (PE_PASTA_REPOS, padrão /home/veloso/Veloso).</p>
          <Botao className="mt-4" disabled={acao.ocupado} onClick={() => acao.executar(async () => {
            await api("projetos", { corpo: { nome, caminhoRepositorio: caminho, descricao, modoPortao: "Observacao" } });
            setNovo(false); setNome(""); setDescricao("");
          }, () => "Projeto criado em modo Observação.")}>Criar em modo Observação</Botao>
        </Cartao>
      )}

      <Tabela cabecalho={["Projeto", "Pasta", "Modo do portão", "Última verificação", ""]} vazio={dados?.length === 0}>
        {dados?.map((p) => (
          <tr key={p.id}>
            <td className="px-3 py-3">
              <div className="font-medium">{p.nome}</div>
              {p.descricao && <div className="text-xs text-apagado">{p.descricao}</div>}
            </td>
            <td className="px-3 py-3 font-mono text-xs text-apagado">{p.caminhoRepositorio}</td>
            <td className="px-3 py-3">
              {dono ? (
                <Escolha
                  rotulo=""
                  valor={p.modoPortao}
                  opcoes={[["Observacao", "Observação (registra)"], ["Barrar", "Barrar (trava a entrada)"]]}
                  mudar={(m) => acao.executar(() => api(`projetos/${p.id}`, { metodo: "PUT", corpo: { ...p, modoPortao: m } }), () => `Portão de ${p.nome}: ${m === "Barrar" ? "barrando" : "só observando"}.`)}
                />
              ) : <Selo valor={p.modoPortao} />}
            </td>
            <td className="px-3 py-3">
              {p.ultimaVerificacao ? (
                <Link href={`/verificacoes/${p.ultimaVerificacao.id}`} className="group block">
                  <div className="flex items-center gap-2"><Selo valor={p.ultimaVerificacao.portao ?? p.ultimaVerificacao.status} />
                    <span className="text-xs text-apagado group-hover:text-laranja">{dataHora(p.ultimaVerificacao.iniciadaEm)}</span></div>
                  <div className="mt-1 text-xs text-apagado">
                    {p.ultimaVerificacao.erro ?? `${p.ultimaVerificacao.criticos} críticos · ${p.ultimaVerificacao.altos} altos · barraria ${p.ultimaVerificacao.barrariaSeAtivo}`}
                  </div>
                </Link>
              ) : <span className="text-apagado">nunca verificado</span>}
            </td>
            <td className="px-3 py-3 text-right">
              {podeVerificar && (
                <Botao variante="secundario" disabled={rodando !== null} onClick={() => verificar(p)}>
                  <Play size={14} /> {rodando === p.id ? "Verificando…" : "Verificar"}
                </Botao>
              )}
            </td>
          </tr>
        ))}
      </Tabela>
    </>
  );
}
