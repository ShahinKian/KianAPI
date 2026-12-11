#!/usr/bin/env bash
set -euo pipefail
name="kian-supervised-$$"
tmp="$(mktemp -d)"
cleanup(){ docker rm -f "$name" >/dev/null 2>&1 || true; if [[ -n "${auth_pid:-}" ]]; then kill "$auth_pid" 2>/dev/null || true; fi; rm -rf "$tmp"; }
trap cleanup EXIT
cat > "$tmp/auth.py" <<'PY'
from http.server import BaseHTTPRequestHandler, HTTPServer
from datetime import datetime, timezone, timedelta
import json, os
class Handler(BaseHTTPRequestHandler):
    def log_message(self,*args): pass
    def do_POST(self):
        data=json.loads(self.rfile.read(int(self.headers['Content-Length'])))
        if self.path=='/disconnected':
            open(os.environ['DISCONNECT_FILE'],'w').write(data['id'])
            self.send_response(204);self.end_headers();return
        if self.path=='/check':
            allowed=not os.path.exists(os.environ['DENY_FILE'])
            self.send_response(204 if allowed else 403);self.end_headers();return
        if data.get('action')!='publish' or data.get('password')!='fixture':
            self.send_response(403);self.end_headers();return
        body=json.dumps({'expireAt':(datetime.now(timezone.utc)+timedelta(seconds=30)).isoformat()}).encode()
        self.send_response(200);self.send_header('Content-Type','application/json');self.send_header('Content-Length',str(len(body)));self.end_headers();self.wfile.write(body)
HTTPServer(('127.0.0.1',19876),Handler).serve_forever()
PY
DENY_FILE="$tmp/deny" DISCONNECT_FILE="$tmp/disconnected" python3 "$tmp/auth.py" & auth_pid=$!
docker build -t "$name" -f deploy/live/Dockerfile.supervised deploy/live
docker run -d --name "$name" --network host -e MTX_AUTHHTTPADDRESS=http://127.0.0.1:19876/auth -e KIAN_MTX_CHECK_URL=http://127.0.0.1:19876/check -e KIAN_MTX_DISCONNECTED_URL=http://127.0.0.1:19876/disconnected "$name" >/dev/null
for i in $(seq 1 30); do
  if curl -fsS http://127.0.0.1:9997/v3/paths/list >/dev/null; then break; fi
  sleep 1
done
path=live/11111111111111111111111111111111/22222222222222222222222222222222/33333333333333333333333333333333
timeout 22s ffmpeg -hide_banner -loglevel error -re -f lavfi -i sine=frequency=440:sample_rate=44100 -t 20 -c:a aac -f flv "rtmp://127.0.0.1:1935/$path?user=publisher&pass=fixture" & pub=$!
ready=0
for i in $(seq 1 30); do
  if curl -fsS http://127.0.0.1:9997/v3/paths/list | python3 -c 'import json,sys; assert any(x.get("ready") and x.get("source") for x in (json.load(sys.stdin)["items"] or []))'; then ready=1;break;fi
  sleep .3
done
[[ "$ready" == 1 ]]
sleep 3
kill -0 "$pub"
touch "$tmp/deny"
start=$SECONDS
if wait "$pub"; then echo "Revoked publisher completed unexpectedly";exit 1;fi
[[ $((SECONDS-start)) -lt 12 ]]
for i in $(seq 1 30); do
  [[ -s "$tmp/disconnected" ]] && break
  sleep .3
done
[[ -s "$tmp/disconnected" ]]
[[ "$(docker inspect -f '{{.State.Running}}' "$name")" == true ]]

# Exercise SRT through the same supervised, fail-closed engine.
rm -f "$tmp/deny"
srt_path=live/44444444444444444444444444444444/55555555555555555555555555555555/66666666666666666666666666666666
ffmpeg -hide_banner -protocols 2>/dev/null | grep -q 'srt'
timeout 24s ffmpeg -hide_banner -loglevel error -nostdin -re -f lavfi -i sine=frequency=660:sample_rate=44100 -t 20 -c:a aac -f mpegts "srt://127.0.0.1:8890?streamid=publish:$srt_path:publisher:fixture&pkt_size=1316" & srt_pub=$!
srt_connection=""
for i in $(seq 1 30); do
  srt_connection="$(curl -fsS http://127.0.0.1:9997/v3/paths/list | python3 -c 'import json,sys; p=next((x for x in (json.load(sys.stdin).get("items") or []) if x.get("name","").startswith("live/44444444444444444444444444444444/") and x.get("source",{}).get("type")=="srtConn"),None); print(p["source"]["id"] if p else "")' || true)"
  [[ -n "$srt_connection" ]] && break
  kill -0 "$srt_pub" 2>/dev/null || { echo "SRT publisher stopped before admission"; exit 1; }
  sleep .3
done
[[ -n "$srt_connection" ]]
touch "$tmp/deny"
if wait "$srt_pub"; then echo "Revoked SRT publisher completed unexpectedly"; exit 1; fi
for i in $(seq 1 30); do
  [[ -s "$tmp/disconnected" && "$(cat "$tmp/disconnected")" == "$srt_connection" ]] && break
  sleep .3
done
[[ "$(cat "$tmp/disconnected")" == "$srt_connection" ]]
[[ "$(docker inspect -f '{{.State.Running}}' "$name")" == true ]]
# Simulate watchdog crash and require supervisor to stop the media server too.
docker exec "$name" python3 -c 'import os,signal; p=[int(x) for x in os.listdir("/proc") if x.isdigit() and int(x)!=os.getpid() and b"/opt/kian/publisher-watchdog.py" in open("/proc/"+x+"/cmdline","rb").read().split(b"\0")]; assert len(p)==1; os.kill(p[0],signal.SIGKILL)'
timeout 10s docker wait "$name" >/dev/null
[[ "$(docker inspect -f '{{.State.Running}}' "$name")" == false ]]
echo "Supervised gateway revocation and watchdog failure smoke passed"
