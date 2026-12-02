#!/usr/bin/env python3
"""Registra tudo o que entra em dev, hml e main, e marca o que entrou por fora do fluxo.

Fluxo = PR mergeado + esteira-ok verde no commit do PR + (quando o ambiente é "devops") liberado por alguém do DevOps.
Fora disso é exceção (normalmente dono/diretoria usando o poder de passar por cima): fica registrado com quem, quando,
o quê e por quê, para resguardar o time de DevOps.

Registro: branch "auditoria", arquivo auditoria/AAAA.jsonl, uma linha por evento, cada uma com o hash da anterior.
A branch só aceita acréscimo (ruleset "historico": sem force push, sem apagar). Exceção também abre issue.
"""
import base64, hashlib, json, os, sys, urllib.error, urllib.request, yaml
from datetime import datetime, timezone

API = os.environ.get("GITHUB_API_URL", "https://api.github.com")
REPO = os.environ["GITHUB_REPOSITORY"]
TOKEN = os.environ["GH_TOKEN"]
BRANCH_AUDITORIA = "auditoria"


def api(metodo, caminho, corpo=None, ok404=False):
    req = urllib.request.Request(f"{API}/{caminho}", method=metodo, data=json.dumps(corpo).encode() if corpo else None,
                                 headers={"Authorization": f"Bearer {TOKEN}", "Accept": "application/vnd.github+json",
                                          "X-GitHub-Api-Version": "2022-11-28"})
    try:
        with urllib.request.urlopen(req) as r:
            texto = r.read()
            return json.loads(texto) if texto else None
    except urllib.error.HTTPError as e:
        if ok404 and e.code == 404:
            return None
        raise SystemExit(f"{metodo} {caminho}: {e.code} {e.read().decode()[:300]}")


def avaliar(cfg, evento):
    branch = evento["ref"].removeprefix("refs/heads/")
    sha = evento["after"]
    nivel = (cfg.get("liberacao") or {}).get(branch, "todos")
    devops = set(cfg.get("devops") or [])
    quem_enviou = evento.get("pusher", {}).get("name") or os.environ.get("GITHUB_ACTOR")

    prs = [p for p in api("GET", f"repos/{REPO}/commits/{sha}/pulls") or []
           if p.get("merged_at") and p["base"]["ref"] == branch and p.get("merge_commit_sha") == sha]
    motivos, registro = [], {"ambiente": branch, "commit": sha, "liberacao": nivel}
    if not prs:
        motivos.append(f"entrou sem PR (push direto de {quem_enviou})")
        registro.update(quem=quem_enviou, pr=None)
    else:
        pr = api("GET", f"repos/{REPO}/pulls/{prs[0]['number']}")
        quem = (pr.get("merged_by") or {}).get("login") or quem_enviou
        registro.update(quem=quem, pr=pr["number"], titulo=pr["title"], autor=pr["user"]["login"],
                        origem=pr["head"]["ref"])
        checks = api("GET", f"repos/{REPO}/commits/{pr['head']['sha']}/check-runs?check_name=esteira-ok")["check_runs"]
        situacao = checks[0]["conclusion"] if checks else "não rodou"
        registro["esteira_ok"] = situacao
        if situacao != "success":
            motivos.append(f"esteira-ok {situacao}")
        if nivel == "devops" and quem not in devops:
            motivos.append(f"liberado por {quem}, que não é DevOps")
    registro.update(excecao=bool(motivos), motivos=motivos)
    return registro


def gravar(registro):
    ano = registro["quando"][:4]
    caminho = f"auditoria/{ano}.jsonl"
    atual = api("GET", f"repos/{REPO}/contents/{caminho}?ref={BRANCH_AUDITORIA}", ok404=True)
    texto = base64.b64decode(atual["content"]).decode() if atual else ""
    linhas = [l for l in texto.splitlines() if l.strip()]
    anterior = json.loads(linhas[-1])["hash"] if linhas else "0" * 64
    registro["hash_anterior"] = anterior
    registro["hash"] = hashlib.sha256((anterior + json.dumps(registro, sort_keys=True, ensure_ascii=False)).encode()).hexdigest()
    texto += json.dumps(registro, ensure_ascii=False, sort_keys=True) + "\n"
    corpo = {"message": f"auditoria: {registro['ambiente']} {registro['commit'][:7]}{' EXCEÇÃO' if registro['excecao'] else ''}",
             "content": base64.b64encode(texto.encode()).decode(), "branch": BRANCH_AUDITORIA}
    if atual:
        corpo["sha"] = atual["sha"]
    api("PUT", f"repos/{REPO}/contents/{caminho}", corpo)


def avisar(cfg, r):
    devops = " ".join("@" + d for d in cfg.get("devops") or [])
    corpo = "\n".join([
        f"**{r['quem']}** colocou `{r['commit'][:7]}` em **{r['ambiente']}** por fora do fluxo.", "",
        *[f"- {m}" for m in r["motivos"]], "",
        f"PR: #{r['pr']}" if r.get("pr") else "Sem PR.",
        f"Quando: {r['quando']}", f"Registro: branch `auditoria`, hash `{r['hash'][:16]}`", "",
        f"Registrado para resguardar o DevOps ({devops}). Não é bloqueio: a exceção é decisão de quem tem o poder.",
    ])
    api("POST", f"repos/{REPO}/issues", {"title": f"Exceção na esteira: {r['ambiente']} por {r['quem']}",
                                          "body": corpo, "labels": ["auditoria-excecao"]})


def regras_de_antes(evento):
    """As regras valem como estavam ANTES do push: quem passa por cima não se autoriza no mesmo commit."""
    antes = evento.get("before", "")
    if antes and set(antes) != {"0"}:
        a = api("GET", f"repos/{REPO}/contents/.github/esteira.yml?ref={antes}", ok404=True)
        if a:
            return yaml.safe_load(base64.b64decode(a["content"]))
    return yaml.safe_load(open(".github/esteira.yml"))


def mexeu_na_esteira(evento):
    antes = evento.get("before", "")
    if not antes or set(antes) == {"0"}:
        return []
    c = api("GET", f"repos/{REPO}/compare/{antes}...{evento['after']}")
    return sorted(f["filename"] for f in c.get("files", []) if f["filename"].startswith(".github/"))


def main():
    evento = json.load(open(os.environ["GITHUB_EVENT_PATH"]))
    if evento.get("deleted") or set(evento.get("after", "0")) == {"0"}:
        return
    cfg = regras_de_antes(evento)
    r = avaliar(cfg, evento)
    r["arquivos_da_esteira_alterados"] = mexeu_na_esteira(evento)
    r["quando"] = datetime.now(timezone.utc).isoformat(timespec="seconds")
    gravar(r)
    if r["excecao"]:
        avisar(cfg, r)
    with open(os.environ.get("GITHUB_STEP_SUMMARY", "/dev/null"), "a") as s:
        s.write(("### ⚠️ Exceção registrada\n" + "\n".join(f"- {m}" for m in r["motivos"]))
                if r["excecao"] else f"### ✅ {r['ambiente']}: entrou pelo fluxo (PR #{r.get('pr')}, por {r['quem']})")
        s.write("\n")


if __name__ == "__main__":
    sys.exit(main())
