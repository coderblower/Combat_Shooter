#!/usr/bin/env bash
set -euo pipefail

DIR="$(cd "$(dirname "$0")" && pwd)"
WEBGL_DIR="$DIR/Builds/WebGL"
LAN_IP="$(hostname -I | awk '{print $1}')"

if [ -z "${LAN_IP:-}" ]; then
  LAN_IP="localhost"
fi

echo "=== Combat Strike LAN 1v1 Launcher ==="
if [ ! -f "$WEBGL_DIR/index.html" ]; then
  echo "[WARN] WebGL build not found yet at: $WEBGL_DIR"
  echo "       Run Unity build first (CombatStrike -> Build WebGL Player)."
fi

if [ -L /var/www/html/game ] || [ -d /var/www/html/game ]; then
  echo "[OK] Apache endpoint ready: http://${LAN_IP}/game/"
else
  echo "[INFO] To enable Apache http://${LAN_IP}/game (without :8080), run once:"
  echo "       sudo ln -sfn \"$WEBGL_DIR\" /var/www/html/game"
fi

echo "[INFO] Fallback WebGL URL : http://${LAN_IP}:8080/game/"
echo "[INFO] 1v1 WebSocket Port : ws://${LAN_IP}:7777"
echo ""

exec node "$DIR/Server/lan_1v1_server.js"
