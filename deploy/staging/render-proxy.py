#!/usr/bin/env python3
"""Render an operator-reviewed nginx config; never install or reload nginx."""
import argparse
import os
import re
import sys
from pathlib import Path
from urllib.parse import urlsplit

HOST=re.compile(r"(?=.{1,253}\Z)(?:[a-z0-9](?:[a-z0-9-]{0,61}[a-z0-9])?\.)+[a-z](?:[a-z0-9-]{0,61}[a-z0-9])?\Z",re.ASCII)
SERVICES=(("ADMIN",3000,"22m"),("MEDIA",3001,"1m"),("LEARNING",3002,"1m"))

def hostname(value):
    u=urlsplit(value)
    h=u.hostname or ""
    if not HOST.fullmatch(h) or u.scheme!="https" or u.netloc!=h or u.path not in ("","/") or u.query or u.fragment or h.endswith((".invalid",".localhost")):
        raise ValueError("Require canonical, distinct HTTPS DNS origins.")
    return h

def render(values,cert_root="/etc/letsencrypt/live"):
    hosts=[hostname(values.get("KIAN_"+key+"_ORIGIN","")) for key,_,_ in SERVICES]
    if len(set(hosts))!=len(hosts):
        raise ValueError("Portal origins must be distinct.")
    if not re.fullmatch(r"/[A-Za-z0-9_./-]+",cert_root) or ".." in cert_root.split("/"):
        raise ValueError("Invalid certificate root.")
    parts=["# Generated Kian staging virtual hosts. Include inside nginx http context.\n"]
    for h,(_,port,limit) in zip(hosts,SERVICES):
        parts.append(f"""server {{
    listen 80;
    server_name {h};
    return 308 https://{h}$request_uri;
}}
server {{
    listen 443 ssl;
    server_name {h};
    ssl_certificate {cert_root}/{h}/fullchain.pem;
    ssl_certificate_key {cert_root}/{h}/privkey.pem;
    ssl_protocols TLSv1.2 TLSv1.3;
    server_tokens off;
    client_max_body_size {limit};
    client_header_timeout 15s;
    client_body_timeout 30s;
    add_header Strict-Transport-Security "max-age=86400" always;
    add_header X-Content-Type-Options nosniff always;
    add_header Referrer-Policy no-referrer always;
    # No URL logging: signed playback/session URLs must not enter access logs.
    access_log off;
    location / {{
        proxy_pass http://127.0.0.1:{port};
        proxy_http_version 1.1;
        proxy_set_header Host {h};
        proxy_set_header X-Forwarded-Host {h};
        proxy_set_header X-Forwarded-Proto https;
        proxy_set_header X-Forwarded-Port 443;
        proxy_set_header X-Forwarded-For $remote_addr;
        proxy_set_header X-Real-IP $remote_addr;
        proxy_set_header Forwarded "";
        proxy_set_header Connection "";
        proxy_connect_timeout 5s;
        proxy_read_timeout 120s;
        proxy_send_timeout 120s;
        proxy_buffering off;
        proxy_cache off;
    }}
}}
""")
    return "\n".join(parts)

def main():
    parser=argparse.ArgumentParser()
    parser.add_argument("--cert-root",default="/etc/letsencrypt/live")
    args=parser.parse_args()
    print(render(os.environ,args.cert_root),end="")
if __name__=="__main__":
    try:main()
    except ValueError as exc:
        print(str(exc),file=sys.stderr);sys.exit(1)
