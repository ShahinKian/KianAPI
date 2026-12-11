#!/usr/bin/env python3
import os,re,sys
from urllib.parse import urlsplit

def validate(v):
    errors=[]
    for k in ("KIAN_REDIS_PASSWORD","KIAN_RABBIT_PASSWORD"):
        if not re.fullmatch(r"[A-Za-z0-9]{32,128}",v.get(k,"")):errors.append(k+": require 32–128 alphanumeric characters")
    if v.get("KIAN_REDIS_PASSWORD")==v.get("KIAN_RABBIT_PASSWORD"):errors.append("Cache and broker credentials must differ")
    if not re.fullmatch(r"[A-Za-z0-9]{3,64}",v.get("KIAN_RABBIT_USER","")) or v.get("KIAN_RABBIT_USER","").lower()=="guest":errors.append("Require dedicated broker user")
    try:
        u=urlsplit(v.get("KIAN_S3_ENDPOINT",""))
        if u.scheme!="https" or not u.hostname or u.hostname.endswith(".invalid") or u.username or u.password or u.path not in ("","/") or u.query or u.fragment:raise ValueError()
    except ValueError:errors.append("Require trusted HTTPS S3 origin")
    if not re.fullmatch(r"kian-staging-[a-z0-9-]{1,45}",v.get("KIAN_S3_BUCKET","")):errors.append("Require dedicated staging bucket")
    keys=[v.get("KIAN_S3_"+role+"_"+field,"") for role in ("API","WORKER") for field in ("KEY","SECRET")]
    if any(not x.strip() for x in keys) or keys[0]==keys[2] or keys[1]==keys[3]:errors.append("Require separate storage principals")
    return errors
if __name__=="__main__":
    errors=validate(os.environ)
    if errors:print("\n".join(errors),file=sys.stderr);sys.exit(1)
    print("Media staging format checks passed; remote permissions and quota still require verification.")
