#!/usr/bin/env bash
set -euo pipefail
dir=$(mktemp -d)
trap 'rm -rf "$dir"' EXIT
cd "$dir"
printf '1\n00:00:00,000 --> 00:00:01,500\nSynthetic subtitle\n' > subs.srt
ffmpeg -nostdin -v error -f lavfi -i 'color=c=black:s=320x240:r=25:d=2' \
 -f lavfi -i 'sine=frequency=440:duration=2' -f lavfi -i 'sine=frequency=880:duration=2' -i subs.srt \
 -map 0:v -map 1:a -map 2:a -map 3:s -c:v libx264 -threads 1 -c:a aac -c:s mov_text \
 -metadata:s:a:0 language=eng -metadata:s:a:1 language=deu -metadata:s:s:0 language=deu \
 -disposition:a:0 default -disposition:a:1 0 -disposition:s:0 forced source.mp4
ffprobe -v error -show_entries 'stream=index,codec_type,codec_name:stream_tags=language:stream_disposition=default,original,dub,visual_impaired,hearing_impaired,forced' -of json source.mp4 > probe.json
python3 - <<'PY'
import json
s=json.load(open('probe.json'))['streams']
a=[x for x in s if x['codec_type']=='audio']
b=[x for x in s if x['codec_type']=='subtitle']
assert len(a)==2 and len(b)==1
assert [x['tags']['language'] for x in a]==['eng','deu']
assert a[0]['disposition']['default']==1 and b[0]['disposition']['forced']==1
PY
for i in 0 1; do
 mkdir "a$i"
 (cd "a$i"; ffmpeg -nostdin -v error -i ../source.mp4 -map "0:a:$i" -vn -c:a aac -b:a 128k -f hls -hls_time 1 -hls_playlist_type vod -hls_segment_filename 'seg%06d.ts' index.m3u8)
done
ffmpeg -nostdin -v error -i source.mp4 -map 0:s:0 -c:s webvtt subtitles.vtt
python3 - <<'PY'
import pathlib,re
for folder in ['a0','a1']:
 p=pathlib.Path(folder)
 lines=(p/'index.m3u8').read_text().splitlines()
 assert lines[0]=='#EXTM3U' and '#EXT-X-ENDLIST' in lines
 segments=[x for x in lines if x and not x.startswith('#')]
 assert segments and all(re.fullmatch(r'seg[0-9]{6}\.ts',x) and (p/x).stat().st_size>0 for x in segments)
assert pathlib.Path('subtitles.vtt').read_text().startswith('WEBVTT')
assert 'Synthetic subtitle' in pathlib.Path('subtitles.vtt').read_text()
print('FFmpeg multilingual CLI fixtures passed')
PY
