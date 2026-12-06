#!/usr/bin/env bash
set -euo pipefail
variant="${1:-fmp4}"
case "$variant" in
  fmp4|lowLatency) ;;
  *) echo "Unsupported HLS variant: $variant" >&2; exit 2 ;;
esac
name="kian-hls-smoke-${variant}-${BASHPID}"
[[ "$name" =~ ^[a-zA-Z0-9][a-zA-Z0-9_.-]*$ ]] || { echo "Invalid generated container name" >&2; exit 2; }
tmp="$(mktemp -d)"
cleanup(){
  local rc=$?
  if (( rc != 0 )); then
    echo "HLS smoke failed at stage: ${stage:-startup} (exit $rc)"
    docker logs --tail 100 "$name" 2>&1 || true
    for f in master media reload; do
      if [[ -s "$tmp/$f" ]]; then echo "--- $f ---"; sed -n '1,80p' "$tmp/$f"; fi
    done
  fi
  if [[ -n "${pub:-}" ]]; then kill "$pub" 2>/dev/null || true; wait "$pub" 2>/dev/null || true; fi
  docker rm -f "$name" >/dev/null 2>&1 || true
  if [[ -n "${auth_pid:-}" ]]; then kill "$auth_pid" 2>/dev/null || true; wait "$auth_pid" 2>/dev/null || true; fi
  rm -rf "$tmp"
  return "$rc"
}
trap cleanup EXIT
stage=startup
cat > "$tmp/auth.py" <<'PY'
from http.server import BaseHTTPRequestHandler, HTTPServer
from datetime import datetime, timezone, timedelta
import json
class Handler(BaseHTTPRequestHandler):
    def log_message(self,*args): pass
    def do_POST(self):
        data=json.loads(self.rfile.read(int(self.headers['Content-Length'])))
        print('auth action=%s protocol=%s user=%s' % (data.get('action'),data.get('protocol'),data.get('user')),flush=True)
        if data.get('action')=='read' and data.get('protocol')=='hls' and data.get('user')=='kian-reader' and data.get('password')=='fixture-read':
            self.send_response(200);self.end_headers();return
        if data.get('action')!='publish' or data.get('password')!='fixture':
            self.send_response(403);self.end_headers();return
        body=json.dumps({'expireAt':(datetime.now(timezone.utc)+timedelta(seconds=90)).isoformat()}).encode()
        self.send_response(200);self.send_header('Content-Type','application/json');self.send_header('Content-Length',str(len(body)));self.end_headers();self.wfile.write(body)
HTTPServer(('127.0.0.1',19876),Handler).serve_forever()
PY
python3 "$tmp/auth.py" & auth_pid=$!
docker run -d --name "$name" --network host -e MTX_AUTHHTTPADDRESS=http://127.0.0.1:19876/auth -e MTX_LOGLEVEL=debug -e MTX_HLS=yes -e MTX_HLSVARIANT="$variant" -e MTX_HLSALWAYSREMUX=yes -e MTX_HLSSEGMENTDURATION=1s -e MTX_HLSSEGMENTCOUNT=7 -e MTX_HLSPARTDURATION=200ms -v "$PWD/deploy/live/mediamtx.yml:/mediamtx.yml:ro" bluenviron/mediamtx:1.22.1 >/dev/null
for i in $(seq 1 30); do
  if (echo >/dev/tcp/127.0.0.1/1935) 2>/dev/null; then break; fi
  sleep 1
done
path=live/11111111111111111111111111111111/22222222222222222222222222222222/33333333333333333333333333333333
stage=publish
timeout 65s ffmpeg -hide_banner -loglevel error -re -f lavfi -i testsrc2=size=320x240:rate=25 -f lavfi -i sine=frequency=440:sample_rate=44100 -t 60 -c:v libx264 -preset ultrafast -tune zerolatency -pix_fmt yuv420p -g 25 -keyint_min 25 -sc_threshold 0 -c:a aac -f flv "rtmp://127.0.0.1:1935/$path?user=publisher&pass=fixture" & pub=$!
base="http://127.0.0.1:8888/$path"
stage=master
# MediaMTX HLS uses a cookie-check redirect before serving playlists.
# Keep authorized and rejected clients isolated so cached authorization cannot mask failures.
reader_curl(){ curl --location --max-redirs 3 --cookie "$tmp/reader.cookies" --cookie-jar "$tmp/reader.cookies" "$@"; }
bad_curl(){ curl --location --max-redirs 3 --cookie "$tmp/bad.cookies" --cookie-jar "$tmp/bad.cookies" "$@"; }
ready=0
for i in $(seq 1 35); do
  kill -0 "$pub" 2>/dev/null || { echo "Publisher stopped before HLS was ready"; exit 1; }
  status="$(reader_curl --max-time 4 -sS -u kian-reader:fixture-read -o "$tmp/master" -w '%{http_code}' "$base/index.m3u8" || true)"
  echo "HLS master attempt $i: HTTP $status"
  if [[ "$status" == 200 ]] && grep -q '^#EXTM3U' "$tmp/master"; then ready=1;break;fi
  sleep .5
done
[[ "$ready" == 1 ]]
stage=bad-credential
bad_status="$(bad_curl --max-time 5 -sS -o /dev/null -w '%{http_code}' -u kian-reader:wrong "$base/index.m3u8")"
[[ "$bad_status" == 401 || "$bad_status" == 403 ]] || { echo "Expected auth rejection, got $bad_status"; exit 1; }
stage=playlist
first_uri(){ awk ' { sub(/\r$/, "") } NF && $0 !~ /^#/ && !found { print; found=1 }' "$1"; }
child="$(first_uri "$tmp/master")"
if [[ "$child" =~ ^[A-Za-z0-9_-]+\.m3u8$ ]]; then
  reader_curl --max-time 8 -fsS -u kian-reader:fixture-read "$base/$child" > "$tmp/media"
else
  cp "$tmp/master" "$tmp/media"
fi
grep -q '^#EXTM3U' "$tmp/media"
stage=segment
# GAP entries are deliberately unavailable; select the newest complete non-gap segment.
segment="$(awk '{ sub(/\r$/, "") } /^#EXT-X-GAP$/ { gap=1; next } NF && $0 !~ /^#/ { if (!gap) last=$0; gap=0 } END { if (last!="") print last }' "$tmp/media")"
[[ "$segment" =~ ^[A-Za-z0-9_-]+\.(mp4|m4s|ts)$ ]] || { echo "Unsupported segment URI: $segment"; exit 1; }
reader_curl --max-time 8 -fsS -u kian-reader:fixture-read "$base/$segment" > "$tmp/segment"
[[ -s "$tmp/segment" ]]
if [[ "$variant" == lowLatency ]]; then
  stage=partial-playlist
  # The most recent completed partial segment may appear after the final full segment.
  # Count full segment URIs from MEDIA-SEQUENCE, resetting the part index for each segment.
  cat > "$tmp/part.py" <<'PY'
import re, sys
msn = None
part = 0
latest = None
for raw in open(sys.argv[1], encoding='utf-8'):
    line = raw.strip()
    if line.startswith('#EXT-X-MEDIA-SEQUENCE:'):
        msn = int(line.split(':', 1)[1])
    elif line.startswith('#EXT-X-PART:') and msn is not None:
        match = re.search(r'(?:^|[:,])URI="([A-Za-z0-9_-]+\.(?:mp4|m4s))"(?:,|$)', line)
        if not match:
            raise SystemExit('Unsafe or unsupported partial segment URI')
        latest = (msn, part, match.group(1))
        part += 1
    elif line and not line.startswith('#') and msn is not None:
        msn += 1
        part = 0
if latest is None:
    raise SystemExit(1)
print(*latest)
PY
  [[ "$child" =~ ^[A-Za-z0-9_-]+\.m3u8$ ]]
  found=0
  for i in $(seq 1 15); do
    reader_curl --max-time 8 -fsS -u kian-reader:fixture-read "$base/$child" > "$tmp/media"
    if grep -q '^#EXT-X-PART-INF:' "$tmp/media" &&
       grep -q '^#EXT-X-SERVER-CONTROL:.*CAN-BLOCK-RELOAD=YES' "$tmp/media" &&
       python3 "$tmp/part.py" "$tmp/media" > "$tmp/part-info"; then found=1;break;fi
    sleep .2
  done
  [[ "$found" == 1 ]]
  read -r msn part part_uri < "$tmp/part-info"
  stage=partial-segment
  reader_curl --max-time 8 -fsS -u kian-reader:fixture-read "$base/$part_uri" > "$tmp/partial"
  [[ -s "$tmp/partial" ]]
  stage=reload
  # Ask for an already advertised part to verify parameter compatibility without a timing assertion.
  reader_curl --max-time 10 -fsS -u kian-reader:fixture-read "$base/$child?_HLS_msn=$msn&_HLS_part=$part" > "$tmp/reload"
  grep -q '^#EXTM3U' "$tmp/reload"
  grep -q '^#EXT-X-PART:' "$tmp/reload"
fi
stage=complete
echo "Actual MediaMTX $variant HLS origin authentication and segment smoke passed"
