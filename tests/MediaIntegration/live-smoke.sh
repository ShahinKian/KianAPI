#!/usr/bin/env bash
set -euo pipefail
name="kian-mtx-smoke-$$"
tmp="$(mktemp -d)"
cleanup(){ docker rm -f "$name" >/dev/null 2>&1 || true; if [[ -n "${auth_pid:-}" ]]; then kill "$auth_pid" 2>/dev/null || true; fi; rm -rf "$tmp"; }
trap cleanup EXIT
cat > "$tmp/auth.py" <<'PY'
from http.server import BaseHTTPRequestHandler, HTTPServer
from datetime import datetime, timezone, timedelta
import json
class Handler(BaseHTTPRequestHandler):
    def log_message(self,*args): pass
    def do_POST(self):
        data=json.loads(self.rfile.read(int(self.headers['Content-Length'])))
        if data.get('action')!='publish' or data.get('user')!='publisher' or data.get('password')!='fixture':
            self.send_response(403); self.end_headers(); return
        body=json.dumps({'expireAt':(datetime.now(timezone.utc)+timedelta(seconds=5)).isoformat()}).encode()
        self.send_response(200);self.send_header('Content-Type','application/json');self.send_header('Content-Length',str(len(body)));self.end_headers();self.wfile.write(body)
HTTPServer(('127.0.0.1',19876),Handler).serve_forever()
PY
python3 "$tmp/auth.py" & auth_pid=$!
docker run -d --name "$name" --network host -e MTX_AUTHHTTPADDRESS=http://127.0.0.1:19876/auth -v "$PWD/deploy/live/mediamtx.yml:/mediamtx.yml:ro" bluenviron/mediamtx:1.22.1 >/dev/null
for i in $(seq 1 30); do
  if (echo >/dev/tcp/127.0.0.1/1935) 2>/dev/null; then break; fi
  sleep 1
done
path=live/11111111111111111111111111111111/22222222222222222222222222222222/33333333333333333333333333333333
publish(){ timeout 20s ffmpeg -hide_banner -loglevel error -re -f lavfi -i sine=frequency=440:sample_rate=44100 -t "$1" -c:a aac -f flv "rtmp://127.0.0.1:1935/$path?user=publisher&pass=$2"; }
if publish 2 invalid; then echo "Invalid credential accepted"; exit 1; fi
publish 2 fixture
start=$SECONDS
if publish 16 fixture; then echo "Expired publisher not disconnected"; exit 1; fi
elapsed=$((SECONDS-start))
[[ "$elapsed" -ge 3 && "$elapsed" -lt 14 ]]
echo "MediaMTX RTMP authentication and expiry smoke passed"
