#!/usr/bin/env bash
set -euo pipefail
name="kian-relay-smoke-${BASHPID}"
tmp="$(mktemp -d)"
cleanup(){
  local rc=$?
  if ((rc!=0)); then docker logs --tail 60 "$name" 2>&1 || true; fi
  if [[ -n "${pub:-}" ]]; then kill "$pub" 2>/dev/null || true; wait "$pub" 2>/dev/null || true; fi
  docker rm -f "$name" >/dev/null 2>&1 || true
  if [[ -n "${auth_pid:-}" ]]; then kill "$auth_pid" 2>/dev/null || true; wait "$auth_pid" 2>/dev/null || true; fi
  rm -rf "$tmp"
  return "$rc"
}
trap cleanup EXIT
path=live/11111111111111111111111111111111/22222222222222222222222222222222/33333333333333333333333333333333
cat > "$tmp/auth.py" <<'PY'
from http.server import BaseHTTPRequestHandler, HTTPServer
from datetime import datetime, timezone, timedelta
import json
PATH='live/11111111111111111111111111111111/22222222222222222222222222222222/33333333333333333333333333333333'
USER='kian-transcoder-'+'4'*32+'-'+'5'*32
class Handler(BaseHTTPRequestHandler):
    def log_message(self,*args): pass
    def do_POST(self):
        data=json.loads(self.rfile.read(int(self.headers['Content-Length'])))
        valid=data.get('path')==PATH and data.get('protocol')=='rtmp'
        publish=valid and data.get('action')=='publish' and data.get('user')=='publisher' and data.get('password')=='fixture'
        read=valid and data.get('action')=='read' and data.get('user')==USER and data.get('password')=='a'*64
        if not (publish or read):
            self.send_response(403);self.end_headers();return
        body=json.dumps({'expireAt':(datetime.now(timezone.utc)+timedelta(seconds=45 if publish else 25)).isoformat()}).encode()
        self.send_response(200);self.send_header('Content-Type','application/json');self.send_header('Content-Length',str(len(body)));self.end_headers();self.wfile.write(body)
HTTPServer(('127.0.0.1',19876),Handler).serve_forever()
PY
python3 "$tmp/auth.py" & auth_pid=$!
docker run -d --name "$name" --network host -e MTX_AUTHHTTPADDRESS=http://127.0.0.1:19876/auth -v "$PWD/deploy/live/mediamtx-supervised.yml:/mediamtx.yml:ro" bluenviron/mediamtx:1.22.1 >/dev/null
ready=0
for i in $(seq 1 30); do
  if (echo >/dev/tcp/127.0.0.1/1935) 2>/dev/null; then ready=1;break;fi
  sleep 1
done
[[ "$ready" == 1 ]]
timeout 40s ffmpeg -hide_banner -loglevel error -nostdin -re -f lavfi -i sine=frequency=440:sample_rate=44100 -t 38 -c:a aac -f flv "rtmp://127.0.0.1:1935/$path?user=publisher&pass=fixture" & pub=$!
sleep 2
user=kian-transcoder-44444444444444444444444444444444-55555555555555555555555555555555
secret=$(printf 'a%.0s' {1..64})
probe(){
  timeout 14s ffmpeg -hide_banner -loglevel error -nostdin -protocol_whitelist rtmp,tcp -rw_timeout 5000000 -i "rtmp://127.0.0.1:1935/$path?user=$user&pass=$1" -map_metadata -1 -map_chapters -1 -threads 2 -filter_threads 1 -vn -map 0:a:0 -c:a aac -b:a 64k -t 5 -f null -
}
if probe invalid; then echo "Invalid relay secret accepted"; exit 1;fi
kill -0 "$pub"
probe "$secret"
mkdir "$tmp/rolling"
(
  cd "$tmp/rolling"
  timeout 22s ffmpeg -hide_banner -loglevel error -nostdin -protocol_whitelist rtmp,tcp -rw_timeout 5000000 -i "rtmp://127.0.0.1:1935/$path?user=$user&pass=$secret" \
    -map 0:a:0 -map 0:a:0 -vn -c:a aac -b:a:0 64k -b:a:1 128k -threads:a 1 -t 12 \
    -f hls -hls_time 1 -hls_list_size 3 -hls_flags temp_file+independent_segments+delete_segments \
    -hls_delete_threshold 1 -master_pl_name master.m3u8 -var_stream_map 'a:0 a:1' -hls_segment_filename 'a%v_seg%06d.ts' 'a%v_index.m3u8'
  for i in 0 1; do
    grep -q '^#EXT-X-ENDLIST' "a${i}_index.m3u8"
    [[ "$(grep -c '^#EXTINF:' "a${i}_index.m3u8")" == 3 ]]
  done
  [[ "$(grep -c '^#EXT-X-STREAM-INF:' master.m3u8)" == 2 ]]
)
echo "MediaMTX authenticated RTMP diagnostic encoder and rolling HLS smoke passed"
