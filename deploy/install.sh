#!/bin/bash
# Installe ou met à jour le serveur TournoiDelom sur Debian 13. À lancer avec sudo.
set -euo pipefail
export LC_ALL=C
cd "$(dirname "$0")"

fail() { echo "ERROR: $1" >&2; exit 1; }
[ "$(id -u)" = 0 ] || fail "run this script with sudo."
[ "$(uname -m)" = x86_64 ] || fail "this server is built for an x86_64 processor, not $(uname -m)."
[ -f TournoiDelom.Server ] || fail "TournoiDelom.Server must be next to this script."

echo "1/4  System libraries"
apt-get update -qq
DEBIAN_FRONTEND=noninteractive apt-get install -y -qq libssl3t64 libstdc++6 iproute2 >/dev/null

echo "2/4  Copying the server to /opt/tournoidelom"
install -D -m 755 TournoiDelom.Server /opt/tournoidelom/TournoiDelom.Server
install -m 644 tournoidelom.service /etc/systemd/system/tournoidelom.service

echo "3/4  Starting, now and each time the machine starts"
systemctl daemon-reload
systemctl enable --quiet tournoidelom
systemctl restart tournoidelom

echo "4/4  Firewall"
if command -v ufw >/dev/null && ufw status | grep -q "Status: active"; then
    ufw allow 27500/tcp
else
    echo "     ufw is not active: nothing to open there."
fi

for _ in $(seq 15); do
    if ss -ltnH 'sport = :27500' | grep -q . && systemctl is-active --quiet tournoidelom; then
        echo
        echo "The server is running on port 27500."
        exit 0
    fi
    sleep 1
done
journalctl -u tournoidelom -n 20 --no-pager
fail "the server does not start, see the lines above."
