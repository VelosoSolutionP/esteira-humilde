#!/usr/bin/env python3
"""pe-ia: mede as sessões de IA do dev e manda só os números para o painel do proibido-ENTRADA.

O texto dos prompts e o código NUNCA saem da máquina. Sai: tokens por modelo, tempo ativo, branch, repositório e
contagens (quantos pedidos, quantos curtos, quantos sem contexto, quantas correções, interrupções, subagentes...).

Configuração (variáveis de ambiente ou ~/.config/pe-ia/config com linhas CHAVE=valor):
    PE_PAINEL    endereço do painel, ex.: https://painel.suaempresa.com.br
    PE_IA_CHAVE  chave do dev, gerada na tela IA do painel (id.pe_ia_...)

Uso:
    pe-ia.py claude-code                  gancho SessionEnd do Claude Code (lê o JSON do gancho na entrada)
    pe-ia.py claude-code --transcript X   manda uma sessão específica (arquivo .jsonl do Claude Code)
    pe-ia.py importar [pasta] [--dias N]  manda as sessões antigas (padrão: ~/.claude/projects, últimos 30 dias)
    pe-ia.py registrar --ferramenta copilot|cursor|chatgpt|outra --minutos 40 [--custo 0.50]
                       [--prompts N] [--correcoes N] [--branch B] [--repo R]
    pe-ia.py ver --transcript X           mostra o que seria mandado, sem mandar
"""
import argparse
import datetime as dt
import glob
import json
import os
import re
import subprocess
import sys
import urllib.error
import urllib.request
import uuid

PAUSA_MAXIMA_MIN = 5  # intervalo maior que isso entre duas mensagens não conta como tempo ativo

CORRECAO = re.compile(
    r"^\s*(n[ãa]o[\s,.!]|n[ãa]o$|errad|est[áa] errad|t[áa] errad|desfa[zç]|volta|revert|de novo|n[ãa]o era|"
    r"isso n[ãa]o|pare\b|para\b|wrong|no[,.!\s]|undo|that'?s not)", re.IGNORECASE)
CONTEXTO = re.compile(
    r"`|@\S|\w+\.(cs|ts|tsx|js|py|java|go|rb|php|sql|json|ya?ml|md|html|css|sh|xml|csproj|kt|rs)\b|/\w+/|"
    r"\berro\b|\berror\b|exception|stack|trace|linha \d+|line \d+|crit[ée]rio|aceite|deve |should |esperado|expected",
    re.IGNORECASE)


def config():
    c = {}
    arq = os.path.expanduser("~/.config/pe-ia/config")
    if os.path.exists(arq):
        for linha in open(arq, encoding="utf-8"):
            if "=" in linha and not linha.lstrip().startswith("#"):
                k, v = linha.split("=", 1)
                c[k.strip()] = v.strip()
    for k in ("PE_PAINEL", "PE_IA_CHAVE"):
        if os.environ.get(k):
            c[k] = os.environ[k]
    return c


def git(cwd, *args):
    try:
        return subprocess.run(["git", "-C", cwd or ".", *args], capture_output=True, text=True, timeout=5).stdout.strip() or None
    except Exception:
        return None


def data(s):
    try:
        return dt.datetime.fromisoformat(s.replace("Z", "+00:00"))
    except Exception:
        return None


def texto_do_usuario(msg):
    c = msg.get("content")
    if isinstance(c, str):
        return c
    if isinstance(c, list):
        if any(isinstance(b, dict) and b.get("type") == "tool_result" for b in c):
            return None  # resultado de ferramenta, não é pedido do dev
        return " ".join(b.get("text", "") for b in c if isinstance(b, dict) and b.get("type") == "text")
    return None


def ler_linhas(caminho):
    with open(caminho, encoding="utf-8", errors="replace") as f:
        for linha in f:
            try:
                yield json.loads(linha)
            except Exception:
                continue


def somar_tokens(entradas, modelos, vistos):
    for e in entradas:
        if e.get("type") != "assistant":
            continue
        m = e.get("message") or {}
        modelo, u, mid = m.get("model"), m.get("usage") or {}, m.get("id")
        if not modelo or modelo.startswith("<") or not u:
            continue
        if mid and mid in vistos:  # a mesma resposta aparece em várias linhas (uma por bloco)
            continue
        if mid:
            vistos.add(mid)
        t = modelos.setdefault(modelo, {"modelo": modelo, "entrada": 0, "saida": 0, "cacheEscrita5m": 0, "cacheEscrita1h": 0, "cacheLeitura": 0})
        t["entrada"] += u.get("input_tokens") or 0
        t["saida"] += u.get("output_tokens") or 0
        t["cacheLeitura"] += u.get("cache_read_input_tokens") or 0
        cc = u.get("cache_creation") or {}
        h1 = cc.get("ephemeral_1h_input_tokens") or 0
        m5 = cc.get("ephemeral_5m_input_tokens")
        total = u.get("cache_creation_input_tokens") or 0
        t["cacheEscrita1h"] += h1
        t["cacheEscrita5m"] += m5 if m5 is not None else max(total - h1, 0)


def resumir_claude_code(caminho, cwd=None, sessao=None):
    entradas = list(ler_linhas(caminho))
    if not entradas:
        return None
    horas, prompts, curtos, sem_ctx, correcoes, interrupcoes = [], 0, 0, 0, 0, 0
    ferramentas, subagentes, skills, plano, compactacoes = 0, 0, 0, False, 0
    branch = None
    for e in entradas:
        if (q := data(e.get("timestamp") or "")) is not None:
            horas.append(q)
        branch = e.get("gitBranch") or branch
        cwd = cwd or e.get("cwd")
        sessao = sessao or e.get("sessionId")
        if e.get("isCompactSummary") or (e.get("type") == "system" and e.get("subtype") == "compact_boundary"):
            compactacoes += 1
            continue
        if e.get("type") == "user" and not e.get("isMeta") and not e.get("isSidechain"):
            t = texto_do_usuario(e.get("message") or {})
            if t is None:
                continue
            t = t.strip()
            if "[Request interrupted by user" in t:
                interrupcoes += 1
                continue
            if not t or t.startswith("<") or t.startswith("/") or t.startswith("Caveat:"):
                continue  # comando, saída de comando local ou aviso do próprio Claude Code
            prompts += 1
            palavras = len(t.split())
            if palavras < 5:
                curtos += 1
            if palavras < 40 and not CONTEXTO.search(t):
                sem_ctx += 1
            if CORRECAO.match(t):
                correcoes += 1
        elif e.get("type") == "assistant":
            for b in (e.get("message") or {}).get("content") or []:
                if isinstance(b, dict) and b.get("type") == "tool_use":
                    ferramentas += 1
                    nome = b.get("name")
                    if nome in ("Task", "Agent"):
                        subagentes += 1
                    elif nome == "Skill":
                        skills += 1
                    elif nome == "ExitPlanMode":
                        plano = True

    modelos, vistos = {}, set()
    somar_tokens(entradas, modelos, vistos)
    # Subagentes gravam em arquivos próprios ao lado da sessão; o custo deles é da mesma tarefa.
    for sub in glob.glob(os.path.join(caminho[:-6], "subagents", "*.jsonl")):
        somar_tokens(ler_linhas(sub), modelos, vistos)

    if not horas:
        return None
    horas.sort()
    ativos = sum(min((b - a).total_seconds() / 60, PAUSA_MAXIMA_MIN) for a, b in zip(horas, horas[1:]))
    repo = git(cwd, "remote", "get-url", "origin") if cwd and os.path.isdir(cwd) else None
    if not branch and cwd and os.path.isdir(cwd):
        branch = git(cwd, "rev-parse", "--abbrev-ref", "HEAD")
    return {
        "ferramenta": "claude-code", "sessaoId": sessao or os.path.basename(caminho)[:-6],
        "repositorio": repo, "branch": branch,
        "inicio": horas[0].isoformat(), "fim": horas[-1].isoformat(), "minutosAtivos": round(ativos, 1),
        "modelos": list(modelos.values()), "custoUsd": None,
        "prompts": prompts, "promptsCurtos": curtos, "promptsSemContexto": sem_ctx, "correcoes": correcoes,
        "interrupcoes": interrupcoes, "usosDeFerramenta": ferramentas, "subagentes": subagentes, "skills": skills,
        "usouPlano": plano, "compactacoes": compactacoes,
    }


def mandar(sessao, c):
    painel, chave = c.get("PE_PAINEL"), c.get("PE_IA_CHAVE")
    if not painel or not chave:
        print("pe-ia: configure PE_PAINEL e PE_IA_CHAVE (ou ~/.config/pe-ia/config).", file=sys.stderr)
        return False
    req = urllib.request.Request(
        painel.rstrip("/") + "/api/ia/v1/sessoes", data=json.dumps(sessao).encode(), method="POST",
        headers={"Content-Type": "application/json", "Authorization": "ChaveIa " + chave, "User-Agent": "pe-ia"})
    try:
        with urllib.request.urlopen(req, timeout=10) as r:
            resp = json.loads(r.read() or b"{}")
            print(f"pe-ia: sessão enviada (tarefa {resp.get('tarefa') or '-'}, US$ {resp.get('custoUsd', 0):.2f}, nota {resp.get('notaPrompt')}).", file=sys.stderr)
            return True
    except urllib.error.HTTPError as e:
        print(f"pe-ia: o painel recusou ({e.code}): {e.read()[:300].decode(errors='replace')}", file=sys.stderr)
    except Exception as e:
        print(f"pe-ia: não consegui falar com o painel: {e}", file=sys.stderr)
    return False


def main():
    ap = argparse.ArgumentParser(description="Mede sessões de IA e manda só os números para o painel.")
    sp = ap.add_subparsers(dest="cmd", required=True)
    cc = sp.add_parser("claude-code")
    cc.add_argument("--transcript")
    ve = sp.add_parser("ver")
    ve.add_argument("--transcript", required=True)
    im = sp.add_parser("importar")
    im.add_argument("pasta", nargs="?", default=os.path.expanduser("~/.claude/projects"))
    im.add_argument("--dias", type=int, default=30)
    rg = sp.add_parser("registrar")
    rg.add_argument("--ferramenta", required=True, choices=["copilot", "cursor", "chatgpt", "outra"])
    rg.add_argument("--minutos", type=float, required=True)
    rg.add_argument("--custo", type=float)
    rg.add_argument("--prompts", type=int, default=0)
    rg.add_argument("--correcoes", type=int, default=0)
    rg.add_argument("--branch")
    rg.add_argument("--repo")
    a = ap.parse_args()
    c = config()

    if a.cmd == "ver":
        print(json.dumps(resumir_claude_code(a.transcript), indent=2, ensure_ascii=False))
        return
    if a.cmd == "claude-code":
        cwd, sessao, caminho = None, None, a.transcript
        if not caminho:
            try:
                gancho = json.load(sys.stdin)
            except Exception:
                return
            caminho, cwd, sessao = gancho.get("transcript_path"), gancho.get("cwd"), gancho.get("session_id")
        if caminho and os.path.exists(caminho) and (s := resumir_claude_code(caminho, cwd, sessao)):
            mandar(s, c)
        return
    if a.cmd == "importar":
        limite = dt.datetime.now().timestamp() - a.dias * 86400
        arquivos = [f for f in glob.glob(os.path.join(a.pasta, "*", "*.jsonl")) if os.path.getmtime(f) >= limite]
        ok = sum(1 for f in sorted(arquivos) if (s := resumir_claude_code(f)) and s["prompts"] > 0 and mandar(s, c))
        print(f"pe-ia: {ok} de {len(arquivos)} sessões enviadas.", file=sys.stderr)
        return
    if a.cmd == "registrar":
        cwd = os.getcwd()
        fim = dt.datetime.now(dt.timezone.utc)
        mandar({
            "ferramenta": a.ferramenta, "sessaoId": str(uuid.uuid4()),
            "repositorio": a.repo or git(cwd, "remote", "get-url", "origin"),
            "branch": a.branch or git(cwd, "rev-parse", "--abbrev-ref", "HEAD"),
            "inicio": (fim - dt.timedelta(minutes=a.minutos)).isoformat(), "fim": fim.isoformat(), "minutosAtivos": a.minutos,
            "modelos": [], "custoUsd": a.custo, "prompts": a.prompts, "promptsCurtos": 0, "promptsSemContexto": 0,
            "correcoes": a.correcoes, "interrupcoes": 0, "usosDeFerramenta": 0, "subagentes": 0, "skills": 0,
            "usouPlano": False, "compactacoes": 0,
        }, c)


if __name__ == "__main__":
    try:
        main()
    except Exception as e:  # o gancho nunca pode atrapalhar o dev
        print(f"pe-ia: {e}", file=sys.stderr)
    sys.exit(0)
