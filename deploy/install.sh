#!/bin/bash
# Installe ou met à jour le serveur TournoiDelom sur Debian 13. À lancer avec sudo.
set -euo pipefail
export LC_ALL=C
cd "$(dirname "$0")"

fail() { echo "ERREUR : $1" >&2; exit 1; }
[ "$(id -u)" = 0 ] || fail "lancez ce script avec sudo."
[ "$(uname -m)" = x86_64 ] || fail "ce serveur est compilé pour un processeur x86_64, pas $(uname -m)."
[ -f TournoiDelom.Server ] || fail "TournoiDelom.Server doit être à côté de ce script."

echo "1/4  Bibliothèques du système"
apt-get update -qq
DEBIAN_FRONTEND=noninteractive apt-get install -y -qq libssl3t64 libstdc++6 iproute2 >/dev/null

echo "2/4  Copie du serveur dans /opt/tournoidelom"
install -D -m 755 TournoiDelom.Server /opt/tournoidelom/TournoiDelom.Server
install -m 644 tournoidelom.service /etc/systemd/system/tournoidelom.service

echo "3/4  Démarrage, maintenant et à chaque redémarrage de la machine"
systemctl daemon-reload
systemctl enable --quiet tournoidelom
systemctl restart tournoidelom

echo "4/4  Pare-feu"
if command -v ufw >/dev/null && ufw status | grep -q "Status: active"; then
    ufw allow 27500/tcp
else
    echo "     ufw n'est pas actif : rien à ouvrir de ce côté."
fi

for _ in $(seq 15); do
    if ss -ltnH 'sport = :27500' | grep -q . && systemctl is-active --quiet tournoidelom; then
        echo
        echo "Le serveur tourne sur le port 27500."
        exit 0
    fi
    sleep 1
done
journalctl -u tournoidelom -n 20 --no-pager
fail "le serveur ne démarre pas, voir les lignes ci-dessus."
