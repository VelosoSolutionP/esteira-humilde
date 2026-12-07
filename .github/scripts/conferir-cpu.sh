#!/usr/bin/env bash
# Barra binário Linux que exige CPU mais nova que x86-64-v2 (AVX2 e acima).
# Imagens novas de CI (ex.: Ubuntu 26.04) marcam o binário como x86-64-v3, e ele
# não abre em servidor mais antigo ("CPU ISA level is lower than required").
set -euo pipefail
falhou=0
for f in "$@"; do
  isa=$(readelf -n "$f" | sed -n 's/.*x86 ISA needed: //p')
  echo "$f: ${isa:-sem marcação}"
  if grep -qE 'x86-64-v[34]' <<<"$isa"; then
    echo "::error file=$f,title=CPU mínima alta demais::$f exige $isa. Compile numa imagem que gere x86-64 baseline/v2 (ex.: ubuntu-24.04)."
    falhou=1
  fi
done
exit $falhou
