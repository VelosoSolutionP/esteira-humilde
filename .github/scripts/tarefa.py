"""Tarefa a partir do nome da branch: <tipo>/<dev>/<tarefa>, ex.: fix/fabiano.veloso/9999."""
import re

TIPOS_PADRAO = ["feat", "fix", "hotfix", "chore", "refactor", "perf", "docs", "test"]
AMBIENTES = ["dev", "hml", "main"]


def tipos(cfg):
    return (cfg.get("tarefas") or {}).get("tipos") or TIPOS_PADRAO


def ler(cfg, branch):
    """{'tipo', 'dev', 'tarefa'} ou None quando a branch não segue o padrão."""
    m = re.fullmatch(r"(?P<tipo>[a-z]+)/(?P<dev>[A-Za-z0-9._-]+)/(?P<tarefa>[A-Za-z0-9._-]+)", branch or "")
    if not m or m["tipo"] not in tipos(cfg):
        return None
    return {"tipo": m["tipo"], "dev": m["dev"], "tarefa": m["tarefa"]}


def exemplo(cfg, tipo="fix"):
    return f"{tipo}/seu.nome/9999"
