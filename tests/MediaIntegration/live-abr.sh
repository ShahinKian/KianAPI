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

# Audio-only two-rendition output matches the diagnostic worker's flat resource names.
mkdir -p audio
cd audio
timeout 20s ffmpeg -hide_banner -loglevel error -nostdin -f lavfi -i sine=frequency=440:sample_rate=44100 \
 -map 0:a:0 -map 0:a:0 -c:a aac -b:a:0 64k -b:a:1 128k -threads:a 1 -t 5 \
 -f hls -hls_time 1 -hls_list_size 6 -hls_flags temp_file+independent_segments \
 -master_pl_name master.m3u8 -var_stream_map 'a:0 a:1' -hls_segment_filename 'a%v_seg%06d.ts' 'a%v_index.m3u8'
python3 - <<'PY'
from pathlib import Path
import subprocess
master=Path('master.m3u8').read_text()
assert master.count('#EXT-X-STREAM-INF:')==2
for i in range(2):
    text=Path(f'a{i}_index.m3u8').read_text()
    assert '#EXT-X-ENDLIST' in text
    segments=[x for x in text.splitlines() if x and not x.startswith('#')]
    assert 3<=len(segments)<=6
    for name in segments:
        assert name.startswith(f'a{i}_seg') and Path(name).stat().st_size>0
        codec=subprocess.check_output(['ffprobe','-v','error','-select_streams','a:0','-show_entries','stream=codec_name','-of','csv=p=0',name],text=True)
        assert 'aac' in codec
assert sum(x.stat().st_size for x in Path('.').iterdir())<=8*1024*1024
print('Audio multi-rendition HLS diagnostic output verified')
PY

# Exercise actual rolling retention independently of the fixed RTMP authorization deadline.
mkdir -p rolling
cd rolling
timeout 30s ffmpeg -hide_banner -loglevel error -nostdin -f lavfi -i sine=frequency=440:sample_rate=44100 \
 -map 0:a:0 -map 0:a:0 -c:a aac -b:a:0 64k -b:a:1 128k -threads:a 1 -t 12 \
 -f hls -hls_time 1 -hls_list_size 3 -hls_flags temp_file+independent_segments+delete_segments \
 -hls_delete_threshold 1 -master_pl_name master.m3u8 -var_stream_map 'a:0 a:1' -hls_segment_filename 'a%v_seg%06d.ts' 'a%v_index.m3u8'
python3 - <<'PY'
from pathlib import Path
for i in range(2):
    lines=Path(f'a{i}_index.m3u8').read_text().splitlines()
    sequence=int(next(x.split(':')[1] for x in lines if x.startswith('#EXT-X-MEDIA-SEQUENCE:')))
    assert sequence>0
    segments=[x for x in lines if x and not x.startswith('#')]
    assert len(segments)==3
    assert all(Path(x).stat().st_size>0 for x in segments)
    retired=set(x.name for x in Path('.').glob(f'a{i}_seg*.ts'))-set(segments)
    assert len(retired)<=1 and all(x<segments[0] for x in retired)
print('Rolling audio HLS retention verified')
PY

# Flat video output uses the same profile geometry and naming as the bounded worker.
mkdir -p ../video-flat
cd ../video-flat
timeout 35s ffmpeg -hide_banner -loglevel error -nostdin -f lavfi -i testsrc2=size=1280x720:rate=30 -f lavfi -i sine=frequency=440:sample_rate=44100 \
 -filter_complex_threads 1 -filter_complex '[0:v]split=2[x0][x1];[x0]scale=640:360,setsar=1,fps=30[v0];[x1]scale=852:480,setsar=1,fps=30[v1]' \
 -map '[v0]' -map 1:a -map '[v1]' -map 1:a -c:v libx264 -preset ultrafast -threads:v 2 -pix_fmt yuv420p \
 -b:v:0 600k -b:v:1 1000k -g 60 -keyint_min 60 -sc_threshold 0 -flags +cgop -c:a aac -b:a 128k -threads:a 1 -t 6 \
 -f hls -hls_time 2 -hls_list_size 6 -hls_flags temp_file+independent_segments -master_pl_name master.m3u8 \
 -var_stream_map 'v:0,a:0 v:1,a:1' -hls_segment_filename 'v%v_seg%06d.ts' 'v%v_index.m3u8'
python3 - <<'PY'
from pathlib import Path
import json, subprocess
assert Path('master.m3u8').read_text().count('#EXT-X-STREAM-INF:')==2
for i, size in enumerate([(640,360),(852,480)]):
    lines=Path(f'v{i}_index.m3u8').read_text().splitlines()
    assert '#EXT-X-ENDLIST' in lines
    segments=[x for x in lines if x and not x.startswith('#')]
    assert len(segments)==3
    for name in segments:
        assert name.startswith(f'v{i}_seg') and Path(name).stat().st_size>0
        data=json.loads(subprocess.check_output(['ffprobe','-v','error','-show_entries','stream=codec_type,codec_name,width,height','-of','json',name]))
        video=next(x for x in data['streams'] if x['codec_type']=='video')
        assert video['codec_name']=='h264' and (video['width'],video['height'])==size
        assert any(x['codec_type']=='audio' and x['codec_name']=='aac' for x in data['streams'])
assert sum(x.stat().st_size for x in Path('.').iterdir())<=8*1024*1024
print('Flat multi-rendition video diagnostic output verified')
PY

# Remux a closed, locally validated video HLS rendition to a draft upload input.
timeout 20s ffmpeg -nostdin -v error -protocol_whitelist file -i v1_index.m3u8 -map_metadata -1 -map_chapters -1 -map 0:v:0 -map 0:a:0 -c copy -t 15 -fs 16777216 -movflags +faststart recording.mp4
test -s recording.mp4
ffprobe -v error -show_entries stream=codec_name -of csv=p=0 recording.mp4 | grep -q h264
ffprobe -v error -show_entries stream=codec_name -of csv=p=0 recording.mp4 | grep -q aac
