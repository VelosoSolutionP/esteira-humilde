#!/usr/bin/env bash
# Monta o pacote de download de um sistema a partir do que o job nativo compilou.
# Uso: .github/scripts/empacotar.sh <rid> <versao>   (rid: linux-x64, osx-arm64, win-x64)
# Gera dist/proibido-entrada-<rid>.tar.gz (ou .zip no Windows). O nome não leva versão
# para o link releases/latest/download/... nunca mudar.
set -euo pipefail
rid=$1 versao=$2
nome=proibido-entrada-$rid
pac=pacote/$nome
rm -rf pacote dist && mkdir -p "$pac" dist

cp -r saida/bin saida/lib include wrappers LICENSE "$pac"/
rm -f "$pac"/wrappers/repo-de-teste.sh
find "$pac" \( -name __pycache__ -o -name '*.pdb' -o -name '*.dbg' -o -name '*.dSYM' -o -name '*.lib' -o -name '*.exp' \) -prune -exec rm -rf {} +

case $rid in
  win-*)   exe='bin\pe.exe'; lib='lib\libpe.dll' ;;
  osx-*)   exe=bin/pe;       lib=lib/libpe.dylib ;;
  *)       exe=bin/pe;       lib=lib/libpe.so ;;
esac

cat > "$pac/LEIA-ME.txt" <<TXT
proibido-ENTRADA $versao ($rid) - software livre, LGPL 2.1 ou posterior.
Comunidade DevHumilde, sem custo. Código e documentação:
https://github.com/VelosoSolutionP/esteira-humilde

$exe   linha de comando, não precisa de .NET instalado
   $exe ajuda
   $exe esteira conferir --origem dev --destino hml
$lib   biblioteca nativa (funções PE_*, estilo ACBrLib); cabeçalho em include/pe.h
wrappers/   C, Python, Java, Node, Go, PHP e Delphi/Lazarus

Requisitos: git instalado. Linux x86-64 com glibc 2.34 ou mais nova
(Ubuntu 22.04+, Debian 12+, RHEL 9+); Windows 10+ x64; macOS Apple Silicon.
TXT

case $rid in
  win-*) (cd pacote && 7z a -tzip -bso0 "../dist/$nome.zip" "$nome") ;;
  *)     chmod +x "$pac/bin/pe" && tar -C pacote -czf "dist/$nome.tar.gz" "$nome" ;;
esac
ls -la dist
