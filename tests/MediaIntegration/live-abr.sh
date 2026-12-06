#!/usr/bin/env bash
set -euo pipefail
tmp="$(mktemp -d)"
trap 'rm -rf "$tmp"' EXIT
cd "$tmp"
mkdir -p v0 v1
# A single FFmpeg graph shares an input clock and aligned 2-second GOPs.
timeout 35s ffmpeg -hide_banner -loglevel error -nostdin -filter_complex_threads 1 \
 -f lavfi -i testsrc2=size=640x360:rate=30 -f lavfi -i sine=frequency=440:sample_rate=48000 \
 -t 8 -filter_complex '[0:v]split=2[a][b];[a]scale=320:180[v0];[b]scale=640:360[v1]' \
 -map '[v0]' -map 1:a -map '[v1]' -map 1:a \
 -c:v libx264 -preset ultrafast -threads:v 2 -pix_fmt yuv420p -g 60 -keyint_min 60 -sc_threshold 0 \
 -b:v:0 300k -b:v:1 600k -c:a aac -b:a 64k \
 -f hls -hls_time 2 -hls_list_size 4 -hls_flags independent_segments \
 -master_pl_name master.m3u8 -var_stream_map 'v:0,a:0 v:1,a:1' \
 -hls_segment_filename 'v%v/seg%03d.ts' 'v%v/index.m3u8'
python3 - <<'PY'
from pathlib import Path
import subprocess, json
master=Path('master.m3u8').read_text()
assert master.count('#EXT-X-STREAM-INF:')==2
durations=[]
for i, dims in enumerate([(320,180),(640,360)]):
    playlist=Path(f'v{i}/index.m3u8')
    lines=playlist.read_text().splitlines()
    assert '#EXT-X-INDEPENDENT-SEGMENTS' in lines
    segments=[x for x in lines if x and not x.startswith('#')]
    assert len(segments)>=3
    durations.append([float(x.split(':',1)[1].split(',')[0]) for x in lines if x.startswith('#EXTINF:')])
    for name in segments:
        assert '/' not in name
        path=playlist.parent/name
        assert path.stat().st_size>0
        data=json.loads(subprocess.check_output(['ffprobe','-v','error','-select_streams','v:0','-show_entries','stream=width,height','-of','json',str(path)]))
        stream=data['streams'][0]
        assert (stream['width'],stream['height'])==dims
assert len(durations[0])==len(durations[1])
assert all(abs(a-b)<0.05 for a,b in zip(*durations)),durations
print('Synthetic multi-rendition FFmpeg HLS ladder verified')
PY
