#!/usr/bin/env bash
# Monta um repositório de cenário para testar os wrappers: dev com "feature A" não promovida e feat/x criada da dev.
#   dev -> hml : Promocao (aprovado)     feat/x -> main : PulandoAmbiente (barrado)
set -euo pipefail
pasta="${1:?uso: repo-de-teste.sh <pasta>}"
rm -rf "$pasta"; mkdir -p "$pasta"; cd "$pasta"
export GIT_AUTHOR_NAME=teste GIT_COMMITTER_NAME=teste GIT_AUTHOR_EMAIL=teste@exemplo GIT_COMMITTER_EMAIL=teste@exemplo
git init -q -b main
c() { git commit -q --allow-empty -m "$1"; }
c base; git branch hml; git branch dev
git switch -q dev; c "feature A"
git switch -q -c feat/x; c X
for b in dev hml main; do git update-ref "refs/remotes/origin/$b" "$b"; done
echo "$pasta"
