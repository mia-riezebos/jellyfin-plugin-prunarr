#!/usr/bin/env bash
# Port-forward past Authentik, then run. Creds live in .env (gitignored).
set -euo pipefail
cd "$(dirname "$0")"
source .env
kubectl -n media port-forward svc/jellyfin 18096:8096 >/tmp/pf-jf.log 2>&1 &
JF_PID=$!
kubectl -n media port-forward svc/radarr 17878:7878 >/tmp/pf-ra.log 2>&1 &
RA_PID=$!
kubectl -n media port-forward svc/sonarr 18989:8989 >/tmp/pf-so.log 2>&1 &
SO_PID=$!
cleanup(){ kill $JF_PID $RA_PID $SO_PID 2>/dev/null || true; }
trap cleanup EXIT
for _ in $(seq 1 30); do
  curl -sf -m 2 -o /dev/null "$RA_URL/api/v3/system/status" -H "X-Api-Key: $RA_KEY" && break || sleep 1
done
python3 "$@"
