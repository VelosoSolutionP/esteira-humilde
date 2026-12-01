#!/usr/bin/env bash
# Instala o agente do proibido-ENTRADA neste servidor.
# Uso: ./instalar.sh <endereço do painel> <convite>
set -euo pipefail
cd "$(dirname "$0")"

command -v docker >/dev/null || { echo "Precisa do Docker instalado."; exit 1; }
docker compose version >/dev/null 2>&1 || { echo "Precisa do plugin docker compose."; exit 1; }

painel="${1:-}"; convite="${2:-}"
[ -n "$painel" ] || read -rp "Endereço do painel (https://...): " painel
[ -n "$convite" ] || read -rsp "Convite gerado no painel: " convite && echo
case "$convite" in pe_mat_*) ;; *) echo "Convite inválido: ele começa com pe_mat_."; exit 1;; esac

if [ ! -f .env ]; then
  umask 077
  cp .env.exemplo .env
fi
chmod 600 .env
sed -i "s|^PE_PAINEL=.*|PE_PAINEL=${painel}|; s|^PE_MATRICULA=.*|PE_MATRICULA=${convite}|" .env
mkdir -p sem-repositorios

docker compose up -d
echo "Agente subindo. Acompanhe: docker compose logs -f agente"
echo "Em até 1 minuto ele aparece no painel, na tela Agentes."
