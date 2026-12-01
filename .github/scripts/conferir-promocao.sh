#!/usr/bin/env bash
# Confere um PR antes de entrar em hml ou main. Variáveis: EVENTO, ORIGEM, DESTINO, SHA_ORIGEM.
# Erros saem como anotação no PR (::error) e no resumo da execução, com o comando para corrigir.
set -euo pipefail

falhar() { # título, mensagem, [comandos para corrigir], [commits]
  echo "::error title=$1::$2"
  {
    echo "### ❌ $1"
    echo "$2"
    if [ -n "${4:-}" ]; then echo; echo '```'; echo "$4"; echo '```'; fi
    if [ -n "${3:-}" ]; then echo; echo "Para corrigir:"; echo '```bash'; echo "$3"; echo '```'; fi
  } >> "${GITHUB_STEP_SUMMARY:-/dev/stdout}"
  [ -n "${4:-}" ] && echo "$4"
  exit 1
}

if [ "$EVENTO" != "pull_request" ]; then echo "Não é PR; nada a conferir."; exit 0; fi

case "$DESTINO" in
  hml)  abaixo=dev     abaixo_todos="dev"     acima=main ;;
  main) abaixo=hml     abaixo_todos="dev hml" acima="" ;;
  *)    echo "PR para '$DESTINO': livre (conflito comum o GitHub já mostra)."; exit 0 ;;
esac

# Retorno de hotfix (main → hml): é o que resolve divergência, não confere mais nada.
if [ -n "$acima" ] && [ "$ORIGEM" = "$acima" ]; then
  echo "Retorno de '$acima' para '$DESTINO': ok."; exit 0
fi

# Commits com conteúdo em $2 que faltam em $1. Merge commit da própria promoção não conta.
faltando() { git log --no-merges --oneline "$1..$2"; }

# 1) A origem precisa ter tudo o que já está no destino.
if [ -n "$(faltando "$SHA_ORIGEM" "origin/$DESTINO")" ]; then
  falhar "Histórico divergente" \
    "'$DESTINO' tem commits que '$ORIGEM' não tem (hotfix ou merge que não voltou). Traga '$DESTINO' para '$ORIGEM' antes." \
    "git switch $ORIGEM && git pull && git merge origin/$DESTINO && git push" \
    "$(faltando "$SHA_ORIGEM" "origin/$DESTINO" | head -20)"
fi

# 2) Promoção normal: ambiente de baixo para o de cima.
if [ "$ORIGEM" = "$abaixo" ]; then
  echo "Promoção $ORIGEM → $DESTINO: ok."; exit 0
fi

# 3) Branch criada a partir do ambiente (hotfix): não pode levar junto trabalho de nenhum ambiente
#    de baixo que ainda não chegou em '$DESTINO'.
for amb in $abaixo_todos; do
  base=$(git merge-base "$SHA_ORIGEM" "origin/$amb")
  if [ -n "$(faltando "origin/$DESTINO" "$base")" ]; then
    falhar "Pulando ambiente" \
      "'$ORIGEM' carrega commits de '$amb' que ainda não passaram por '$DESTINO'. Crie a branch a partir de '$DESTINO' ou siga a promoção dev → hml → main." \
      "git switch -c $ORIGEM-$DESTINO origin/$DESTINO && git cherry-pick <seus commits>" \
      "$(faltando "origin/$DESTINO" "$base" | head -20)"
  fi
done
echo "Branch '$ORIGEM' criada a partir de '$DESTINO': ok."
