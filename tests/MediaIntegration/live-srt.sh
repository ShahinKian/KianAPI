#!/usr/bin/env bash
set -euo pipefail
name="kian-srt-smoke-\${BASHPID}"
tmp="$(mktemp -d)"
pub=""
auth_pid=""
cleanup(){
  local rc=$?
  if ((rc!=0)); then docker logs --tail 80 "$name" 2>&1 || true; fi
  if [[ -n "$pub" ]]; then kill "$pub" 2>/dev/null || true; wait "$pub" 2>/dev/null || true; fi
  docker rm -f "$name" >/dev/null 2>&1 || true
  if [[ -n "$auth_pid" ]]; then kill "$auth_pid" 2>/dev/null || true; wait "$auth_pid" 2>/dev/null || true; fi
  rm -rf "$tmp"
  return "$rc"
}
trap cleanup EXIT
ffmpeg -hide_banner -protocols 2>/dev/null | grep -q 'srt'
path=live/11111111111111111111111111111111/22222222222222222222222222222222/33333333333333333333333333333333
cat > "$tmp/auth.py" <<'PY'
from http.server import BaseHTTPRequestHandler, HTTPServer
from datetime import datetime, timezone, timedelta
import json, os
PATH=os.environ["LIVE_PATH"]
LOG=os.environ["AUTH_LOG"]
class Handler(BaseHTTPRequestHandler):
    def log_message(self,*args): pass
    def do_POST(self):
        data=json.loads(self.rfile.read(int(self.headers.get("Content-Length","0"))))
        accepted=(data.get("action")=="publish" and data.get("protocol")=="srt" and
                  data.get("path")==PATH and data.get("user")=="publisher" and
                  data.get("password")=="fixture")
        # Persist decision metadata only; never store credentials.
        with open(LOG,"a",encoding="utf-8") as f:
            f.write(json.dumps({"action":data.get("action"),"protocol":data.get("protocol"),
                "path":data.get("path"),"user":data.get("user"),"accepted":accepted})+"\n")
        if not accepted:
            self.send_response(403); self.end_headers(); return
        body=json.dumps({"expireAt":(datetime.now(timezone.utc)+timedelta(seconds=7)).isoformat()}).encode()
        self.send_response(200); self.send_header("Content-Type","application/json")
        self.send_header("Content-Length",str(len(body))); self.end_headers(); self.wfile.write(body)
HTTPServer(("127.0.0.1",19876),Handler).serve_forever()
PY
LIVE_PATH="$path" AUTH_LOG="$tmp/auth.jsonl" python3 "$tmp/auth.py" & auth_pid=$!
docker run -d --name "$name" --network host -e MTX_AUTHHTTPADDRESS=http://127.0.0.1:19876/auth \
  -v "$PWD/deploy/live/mediamtx.yml:/mediamtx.yml:ro" bluenviron/mediamtx:1.22.1 >/dev/null
# Verify that the invalid credential actually reached the MediaMTX auth callback.
bad="srt://127.0.0.1:8890?streamid=publish:$path:publisher:wrong&pkt_size=1316"
set +e
timeout 8s ffmpeg -hide_banner -loglevel error -nostdin -re -f lavfi -i sine=frequency=440:sample_rate=44100 -t 3 -c:a aac -f mpegts "$bad" >/dev/null 2>&1
bad_rc=$?
set -e
[[ "$bad_rc" -ne 0 ]]
for i in $(seq 1 20); do
  [[ -s "$tmp/auth.jsonl" ]] && break
  sleep .25
done
python3 - "$tmp/auth.jsonl" "$path" <<'PY'
import json,sys
rows=[json.loads(x) for x in open(sys.argv[1],encoding="utf-8")]
assert any(x.get("protocol")=="srt" and x.get("action")=="publish" and x.get("path")==sys.argv[2] and not x.get("accepted") for x in rows), "invalid SRT credentials never reached the real engine auth callback"
PY
# Exercise the standard SRT stream-id syntax used by hardware encoders.
standard="#!::m=publish,r=$path,u=publisher,s=fixture"
encoded="$(python3 - "$standard" <<'PY'
import sys,urllib.parse
print(urllib.parse.quote(sys.argv[1],safe=":,=!"))
PY
)"
standard_url="srt://127.0.0.1:8890?streamid=$encoded&pkt_size=1316"
timeout 8s ffmpeg -hide_banner -loglevel error -nostdin -re -f lavfi -i sine=frequency=440:sample_rate=44100 -t 2 -c:a aac -f mpegts "$standard_url" >/dev/null 2>&1
# A valid custom stream-id must be closed by MediaMTX at expireAt, not run to completion.
valid="srt://127.0.0.1:8890?streamid=publish:$path:publisher:fixture&pkt_size=1316"
start=$SECONDS
set +e
timeout 16s ffmpeg -hide_banner -loglevel error -nostdin -re -f lavfi -i sine=frequency=550:sample_rate=44100 -t 14 -c:a aac -f mpegts "$valid" >/dev/null 2>&1
valid_rc=$?
set -e
elapsed=$((SECONDS-start))
[[ "$valid_rc" -ne 0 && "$valid_rc" -ne 124 ]]
[[ "$elapsed" -ge 4 && "$elapsed" -lt 13 ]]
python3 - "$tmp/auth.jsonl" "$path" <<'PY'
import json,sys
rows=[json.loads(x) for x in open(sys.argv[1],encoding="utf-8")]
valid=[x for x in rows if x.get("protocol")=="srt" and x.get("action")=="publish" and x.get("path")==sys.argv[2] and x.get("accepted")]
assert len(valid)>=2, "valid custom and standard SRT stream IDs were not both authorized"
PY
echo "MediaMTX SRT custom/standard stream IDs, credential rejection and fixed expiry smoke passed"
