#!/usr/bin/env python3
"""Registra tudo o que entra em dev, hml e main, mede cada tarefa e avisa quando alguém precisa de ajuda.

Fluxo = PR mergeado + esteira-ok verde no commit do PR + (quando o ambiente é "devops") liberado por alguém do DevOps.
Fora disso é exceção (normalmente dono/diretoria usando o poder de passar por cima): fica registrado com quem, quando,
o quê e por quê, para resguardar o time de DevOps.

Cada linha também mede a entrega: qual tarefa e dev (pelo nome da branch), quando o PR abriu, o primeiro commit,
quantas vezes a esteira barrou o PR e quais tarefas chegaram no ambiente com este push. Quando a mesma tarefa volta
N vezes (voltas.avisar_em no esteira.yml), o tech lead e o gestor recebem aviso: issue, e opcionalmente Teams/Slack
e e-mail.

Registro: branch "auditoria", arquivo auditoria/AAAA.jsonl, uma linha por evento, cada uma com o hash da anterior.
A branch só aceita acréscimo (ruleset "historico": sem force push, sem apagar). Exceção também abre issue.
"""
import base64, hashlib, json, os, smtplib, subprocess, sys, urllib.error, urllib.request, yaml
from datetime import datetime, timezone
from email.message import EmailMessage

sys.path.insert(0, os.path.dirname(__file__))
import tarefa as tarefas  # noqa: E402

API = os.environ.get("GITHUB_API_URL", "https://api.github.com")
REPO = os.environ.get("GITHUB_REPOSITORY", "")
TOKEN = os.environ.get("GH_TOKEN", "")
BRANCH_AUDITORIA = "auditoria"
VOLTAS = ["reabriu", "esteira_barrou", "hotfix", "qa_reprovou"]
NOMES_VOLTA = {"reabriu": "Reabriu", "esteira_barrou": "Esteira barrou", "hotfix": "Hotfix em produção",
               "qa_reprovou": "QA reprovou"}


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


# ---------- O que entrou ----------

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
                        origem=pr["head"]["ref"], pr_aberto_em=pr["created_at"])
        checks = api("GET", f"repos/{REPO}/commits/{pr['head']['sha']}/check-runs?check_name=esteira-ok")["check_runs"]
        situacao = checks[0]["conclusion"] if checks else "não rodou"
        registro["esteira_ok"] = situacao
        if situacao != "success":
            motivos.append(f"esteira-ok {situacao}")
        if nivel == "devops" and quem not in devops:
            motivos.append(f"liberado por {quem}, que não é DevOps")
        t = tarefas.ler(cfg, pr["head"]["ref"])
        if t:
            registro.update(t)
            registro.update(medir_pr(pr))
    registro.update(excecao=bool(motivos), motivos=motivos)
    return registro


def medir_pr(pr):
    """Primeiro commit e quantas vezes a esteira barrou: commit com esteira-ok vermelha que precisou de outro commit."""
    commits = api("GET", f"repos/{REPO}/pulls/{pr['number']}/commits?per_page=100") or []
    datas = [c["commit"]["author"]["date"] for c in commits if c.get("commit", {}).get("author")]
    falhas = 0
    for c in commits[-30:]:
        if c["sha"] == pr["head"]["sha"]:
            continue  # o último é o que entrou
        runs = (api("GET", f"repos/{REPO}/commits/{c['sha']}/check-runs?check_name=esteira-ok") or {}).get("check_runs", [])
        if runs and runs[0].get("conclusion") == "failure":
            falhas += 1
    return {"primeiro_commit_em": min(datas) if datas else pr["created_at"], "esteira_falhas": falhas}


# ---------- Histórico e medição ----------

def ler_historico():
    """Todas as linhas já gravadas (todos os anos), em ordem."""
    pasta = api("GET", f"repos/{REPO}/contents/auditoria?ref={BRANCH_AUDITORIA}", ok404=True) or []
    linhas = []
    for arq in sorted((a for a in pasta if a["name"].endswith(".jsonl")), key=lambda a: a["name"]):
        conteudo = api("GET", f"repos/{REPO}/contents/{arq['path']}?ref={BRANCH_AUDITORIA}")
        linhas += [json.loads(l) for l in base64.b64decode(conteudo["content"]).decode().splitlines() if l.strip()]
    return linhas


def tarefa_do(cfg, r):
    """Linhas antigas não têm o campo tarefa: lê da branch de origem."""
    if r.get("tarefa"):
        return r["tarefa"], r.get("dev"), r.get("tipo")
    t = tarefas.ler(cfg, r.get("origem"))
    return (t["tarefa"], t["dev"], t["tipo"]) if t else (None, None, None)


def ancestral(commit, de):
    return bool(commit and de) and subprocess.run(["git", "merge-base", "--is-ancestor", commit, de],
                                                  capture_output=True).returncode == 0


def chegaram(cfg, historico, antes, depois):
    """Tarefas que passaram a existir no ambiente com este push (pelo grafo do git, vale para promoção e hotfix)."""
    sem_antes = not antes or set(antes) == {"0"}
    saida = {}
    for r in historico:
        t, dev, _ = tarefa_do(cfg, r)
        if t and t not in saida and ancestral(r["commit"], depois) and (sem_antes or not ancestral(r["commit"], antes)):
            saida[t] = dev
    return [{"tarefa": t, "dev": d} for t, d in saida.items()]


def voltas(cfg, historico, t):
    """Voltas da tarefa que a esteira enxerga. qa_reprovou é contado no painel, que tem as execuções do QA."""
    regs = sorted((r for r in historico if tarefa_do(cfg, r)[0] == t), key=lambda r: r["quando"])
    em_dev = [r for r in regs if r["ambiente"] == tarefas.AMBIENTES[0] and r.get("pr")]
    prod = [r["quando"] for r in historico if r["ambiente"] == tarefas.AMBIENTES[-1]
            and any(c["tarefa"] == t for c in r.get("chegaram") or [])]
    primeiro_prod = min(prod) if prod else None
    v = {
        "reabriu": max(0, len(em_dev) - 1),
        "esteira_barrou": sum(r.get("esteira_falhas") or 0 for r in regs),
        "hotfix": sum(1 for r in regs if tarefa_do(cfg, r)[2] == "hotfix" and primeiro_prod and r["quando"] > primeiro_prod),
    }
    contar = set((cfg.get("voltas") or {}).get("contar") or VOLTAS)
    return v, sum(n for k, n in v.items() if k in contar)


def alerta_para(cfg, historico, r):
    """Alerta quando a tarefa deste PR atinge voltas.avisar_em e passou do último alerta já dado."""
    if not r.get("tarefa"):
        return None
    limite = int((cfg.get("voltas") or {}).get("avisar_em") or 2)
    detalhe, total = voltas(cfg, historico, r["tarefa"])
    ja = max((a["voltas"] for x in historico[:-1] for a in x.get("alertas") or [] if a["tarefa"] == r["tarefa"]), default=0)
    if total >= limite and total > ja:
        return {"tarefa": r["tarefa"], "dev": r.get("dev"), "voltas": total, "detalhe": detalhe}
    return None


# ---------- Gravar e avisar ----------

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


def avisar_excecao(cfg, r):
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


def texto_ajuda(cfg, historico, a, r):
    lid = cfg.get("lideranca") or {}
    marcar = " ".join(sorted({"@" + x for x in (lid.get("techlead") or []) + (lid.get("gestor") or [])}))
    contar = (cfg.get("voltas") or {}).get("contar") or VOLTAS
    linhas_tempo = [f"- {x['quando'][:16].replace('T', ' ')} UTC · {x['ambiente']} · PR #{x.get('pr')}"
                    + (f" · esteira barrou {x['esteira_falhas']}x" if x.get("esteira_falhas") else "")
                    for x in historico if tarefa_do(cfg, x)[0] == a["tarefa"]]
    detalhe = " · ".join(f"{NOMES_VOLTA[k]}: {a['detalhe'][k]}" for k in a["detalhe"] if k in contar)
    return "\n".join([
        f"**A tarefa {a['tarefa']} voltou {a['voltas']} vezes.** Quem está nela pode precisar de ajuda.", "",
        f"- Dev: **{a['dev']}** (PR #{r.get('pr')} de @{r.get('autor')})",
        f"- {detalhe}",
        "- QA reprovou: contado no painel, junto com estas." if "qa_reprovou" in contar else "", "",
        "Linha do tempo:", *linhas_tempo, "",
        f"{marcar} — não é punição: é sinal para alguém sentar junto, rever o escopo ou pedir apoio.",
    ])


def avisar_ajuda(cfg, historico, a, r):
    corpo = texto_ajuda(cfg, historico, a, r)
    titulo = f"Tarefa {a['tarefa']} precisa de ajuda ({a['dev']})"
    abertas = api("GET", f"repos/{REPO}/issues?labels=tarefa-precisa-ajuda&state=open&per_page=100") or []
    existente = next((i for i in abertas if i["title"].startswith(f"Tarefa {a['tarefa']} ")), None)
    if existente:
        api("POST", f"repos/{REPO}/issues/{existente['number']}/comments", {"body": corpo})
    else:
        api("POST", f"repos/{REPO}/issues", {"title": titulo, "body": corpo, "labels": ["tarefa-precisa-ajuda"]})
    texto_plano = corpo.replace("**", "")
    for canal, f in (("webhook", webhook), ("e-mail", email)):
        try:
            f(titulo, texto_plano)
        except Exception as e:  # o registro já está gravado: aviso que falha não derruba a auditoria
            print(f"::warning title=Aviso por {canal} falhou::{e}")


def webhook(titulo, texto):
    url = os.environ.get("PE_AVISO_WEBHOOK")
    if not url:
        return
    req = urllib.request.Request(url, method="POST", headers={"Content-Type": "application/json"},
                                 data=json.dumps({"text": f"{titulo}\n\n{texto}"}).encode())
    urllib.request.urlopen(req, timeout=15).read()


def email(titulo, texto):
    host, para = os.environ.get("PE_SMTP_HOST"), os.environ.get("PE_AVISO_EMAILS")
    if not host or not para:
        return
    m = EmailMessage()
    m["Subject"], m["From"], m["To"] = titulo, os.environ.get("PE_SMTP_DE") or os.environ.get("PE_SMTP_USUARIO"), para
    m.set_content(texto)
    with smtplib.SMTP(host, int(os.environ.get("PE_SMTP_PORTA") or 587), timeout=20) as s:
        s.starttls()
        if os.environ.get("PE_SMTP_USUARIO"):
            s.login(os.environ["PE_SMTP_USUARIO"], os.environ.get("PE_SMTP_SENHA", ""))
        s.send_message(m)


# ---------- Regras ----------

def regras_de_antes(evento):
    """As regras valem como estavam ANTES do push: quem passa por cima não se autoriza no mesmo commit."""
    antes = evento.get("before", "")
    if antes and set(antes) != {"0"}:
        a = api("GET", f"repos/{REPO}/contents/.github/esteira.yml?ref={antes}", ok404=True)
        if a:
            return yaml.safe_load(base64.b64decode(a["content"])) or {}
    return yaml.safe_load(open(".github/esteira.yml")) or {}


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
    historico = ler_historico() + [r]
    r["chegaram"] = chegaram(cfg, historico, evento.get("before"), evento["after"])
    a = alerta_para(cfg, historico, r)
    if a:
        r["alertas"] = [a]
    gravar(r)
    if r["excecao"]:
        avisar_excecao(cfg, r)
    if a:
        avisar_ajuda(cfg, historico, a, r)
    with open(os.environ.get("GITHUB_STEP_SUMMARY", os.devnull), "a") as s:
        s.write(("### ⚠️ Exceção registrada\n" + "\n".join(f"- {m}" for m in r["motivos"]))
                if r["excecao"] else f"### ✅ {r['ambiente']}: entrou pelo fluxo (PR #{r.get('pr')}, por {r['quem']})")
        if r["chegaram"]:
            s.write(f"\n\nChegaram em {r['ambiente']}: " + ", ".join(f"{c['tarefa']} ({c['dev']})" for c in r["chegaram"]))
        if a:
            s.write(f"\n\n### 🆘 Tarefa {a['tarefa']} voltou {a['voltas']} vezes: tech lead e gestor avisados")
        s.write("\n")


if __name__ == "__main__":
    sys.exit(main())
