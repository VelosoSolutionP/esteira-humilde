#!/usr/bin/env python3
"""Barra PR cuja branch não diz qual é a tarefa e de quem é (<tipo>/<dev>/<tarefa>).

Sem isso não dá para medir o tempo de cada tarefa em dev, hml e prod, nem contar as voltas.
Promoção entre ambientes (dev → hml, hml → main) não passa por aqui.
"""
import os, sys, yaml
sys.path.insert(0, os.path.dirname(__file__))
import tarefa


def conferir(cfg, origem, destino):
    """None quando passa; senão a mensagem do erro."""
    if not (cfg.get("tarefas") or {}).get("exigir", True):
        return None
    if origem in tarefa.AMBIENTES:
        return None  # promoção ou retorno de hotfix: a regra de promoção cuida
    t = tarefa.ler(cfg, origem)
    if t is None:
        tipos = ", ".join(tarefa.tipos(cfg))
        return (f"A branch {origem} não segue o padrão <tipo>/<dev>/<tarefa> (tipos: {tipos}). "
                f"Sem ele não dá para medir a tarefa. Exemplo: {tarefa.exemplo(cfg)}. "
                f"Para corrigir: git branch -m {tarefa.exemplo(cfg)} && git push -u origin HEAD, e abra o PR de novo.")
    if destino != tarefa.AMBIENTES[0] and t["tipo"] != "hotfix":
        return (f"PR direto para {destino} só é aceito como hotfix (hotfix/<dev>/<tarefa>). "
                f"Tarefa normal entra por {tarefa.AMBIENTES[0]} e é promovida.")
    return None


def main():
    if os.environ.get("GITHUB_EVENT_NAME") != "pull_request":
        print("Não é PR: nada a conferir.")
        return 0
    cfg = yaml.safe_load(open(".github/esteira.yml")) or {}
    origem, destino = os.environ.get("GITHUB_HEAD_REF", ""), os.environ.get("GITHUB_BASE_REF", "")
    erro = conferir(cfg, origem, destino)
    resumo = open(os.environ.get("GITHUB_STEP_SUMMARY", os.devnull), "a")
    if erro:
        print(f"::error title=Branch fora do padrão::{erro}")
        resumo.write(f"### ❌ Tarefa não identificada\n\n{erro}\n")
        return 1
    t = tarefa.ler(cfg, origem)
    texto = f"tarefa {t['tarefa']} de {t['dev']} ({t['tipo']})" if t else "promoção entre ambientes"
    print(f"Branch ok: {texto}.")
    resumo.write(f"### ✅ Branch ok: {texto}\n")
    return 0


if __name__ == "__main__":
    sys.exit(main())
