#!/usr/bin/env python3
"""Validate staging env without echoing secrets or modifying the host."""
import os, re, sys
from pathlib import Path
from urllib.parse import urlsplit
KEYS=["AUTH","RADIO","ACCESSCONTROL","ADVERTISING","COMMERCIAL","LEARNING","LIBRARY","MEDIA","NOTIFICATIONS","PORTAL","STREAMING","TENANTPROFILE"]
def bootstrap_configuration_valid(password, phone):
    phone=phone.strip()
    if not password.strip() and not phone:
        return True
    return bool(password.strip()) and 8<=len(password)<=1024 and re.fullmatch(r"09[0-9]{9}",phone) is not None

def validate(values):
    errors=[]
    secrets=[values.get(k,"") for k in ["KIAN_SESSION_KEY","KIAN_MEDIA_SESSION_KEY","KIAN_LEARNING_SESSION_KEY"]]
    if any(not re.fullmatch(r"[0-9a-fA-F]{64}",x) for x in secrets) or len(set(x.lower() for x in secrets))!=3:
        errors.append("Require three independent random portal session keys (64 hex).")
    jwt_dir=Path(values.get("KIAN_JWT_KEY_DIRECTORY",""))
    if not jwt_dir.is_absolute() or not (jwt_dir/"signing.pem").is_file() or not (jwt_dir/"previous").is_dir():
        errors.append("Require absolute JWT key directory containing signing.pem and previous/.")
    databases=[]
    for k in KEYS:
        v=values.get("KIAN_"+k+"_SQL","")
        # Conservative staging format; semicolon-containing values are deliberately unsupported.
        fields={}
        for pair in v.split(";"):
            if not pair.strip():continue
            if "=" not in pair: fields={};break
            key,val=pair.split("=",1);key=key.strip().lower()
            if key in fields:fields={};break
            fields[key]=val.strip()
        db=fields.get("database","")
        if not re.fullmatch(r"KianStaging[A-Za-z0-9_]{1,64}",db) or not fields.get("server") or not fields.get("user id") or not fields.get("password") or fields.get("encrypt","").lower()!="true":
            errors.append("Invalid staging SQL settings for "+k)
        databases.append(db.lower())
    if len(set(databases))!=len(KEYS):errors.append("Each context requires its own staging database.")
    for k in ["ADMIN","MEDIA","LEARNING"]:
        try:
            u=urlsplit(values.get("KIAN_"+k+"_ORIGIN",""))
            if u.scheme!="https" or not u.hostname or u.hostname.endswith(".invalid") or u.username or u.password or u.path not in ("","/") or u.query or u.fragment:raise ValueError()
        except ValueError:errors.append("Require real HTTPS origin for "+k)
    root=Path(values.get("KIAN_SOURCE_ROOT",""))
    if not root.is_absolute() or not all((root/r/"Dockerfile").is_file() for r in ["KianFrontAdmin","KianFrontMedia","KianFrontLearning"]):errors.append("Portal source directories missing.")
    password=values.get("KIAN_BOOTSTRAP_PASSWORD","")
    if not bootstrap_configuration_valid(password,values.get("KIAN_BOOTSTRAP_PHONE","")):errors.append("Bootstrap requires an 8-1024 character password and an Iranian mobile number (11 digits starting with 09).")
    return errors
if __name__=="__main__":
    errors=validate(os.environ)
    if errors:
        print("\n".join(errors),file=sys.stderr);sys.exit(1)
    print("Staging configuration preflight passed (format only).")
