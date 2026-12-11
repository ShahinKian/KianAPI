#!/usr/bin/env python3
"""Create and verify a self-contained Linux amd64 Compose image/deployment bundle."""
import argparse,hashlib,json,os,platform,re,shutil,subprocess,sys
from pathlib import Path
PINS={\n 'KianFrontAdmin':'ed3098e2428c7d8b408491353f7e050a1437479d',\n 'KianFrontMedia':'73696a4a9adbacfd607739aed11be68d35b96d13',\n 'KianFrontLearning':'84ab6a5f805ba02b2e9ddcfe566a95103ef77d24',\n}
HERE=Path(__file__).resolve().parent
ROOT=HERE.parents[2]
SERVICES=("gateway","authorization","radio","admin","media","learning","redis","rabbitmq","media-worker")
DEPLOY_FILES=("compose.yaml","compose.media.yaml","compose.media-workspace.yaml","rabbitmq.conf",".env.example","healthcheck.py","render-proxy.py","OFFLINE.md","ALPHA-RUNBOOK.md","offline-bundle.py","MEDIA-ACCEPTANCE.md")
def run(args,capture=True,timeout=7200):
 r=subprocess.run(args,capture_output=capture,text=True,check=True,timeout=timeout);return r.stdout.strip() if capture else ""
def digest(path):
 h=hashlib.sha256()
 with path.open("rb") as f:
  for b in iter(lambda:f.read(1024*1024),b""):h.update(b)
 return h.hexdigest()
def tags(revision):
 if not re.fullmatch(r"[0-9a-f]{40}",revision):raise ValueError("Expected full Git revision.")
 return {s:f"kian-offline/{s}:{revision}" for s in SERVICES}
def overlay(images):return {"services":{s:{"image":tag,"pull_policy":"never"} for s,tag in images.items()}}
def compose_files(root):return ["docker","compose","-f",str(root/"deploy/staging/compose.yaml"),"-f",str(root/"deploy/staging/compose.media.yaml")]
def verify(root,manifest):
 if manifest.get("schemaVersion")!=2 or manifest.get("platform")!="linux/amd64":raise ValueError("Unsupported bundle format.")
 expected=tags(manifest["revision"])
 if set(manifest["images"])!=set(expected):raise ValueError("Incomplete service inventory.")
 for s,tag in expected.items():
  row=manifest["images"][s]
  if row.get("tag")!=tag or not re.fullmatch(r"sha256:[0-9a-f]{64}",row.get("id","")):raise ValueError("Invalid image metadata.")
 for name,sha in manifest.get("sha256",{}).items():
  p=root/name
  if p.is_symlink() or not p.is_file() or digest(p)!=sha:raise ValueError("Bundle checksum mismatch: "+name)
 if set(manifest.get("sha256",{}))!=set(manifest.get("files",[])):raise ValueError("Bundle file inventory mismatch.")
 if json.loads((root/"compose.offline.json").read_text())!=overlay(expected):raise ValueError("Unexpected offline overlay.")
 if manifest.get("frontendRevisions")!=PINS:raise ValueError("Frontend revision pins differ from installer.")
 return expected
def export(root):
 if platform.system()!="Linux" or platform.machine().lower() not in ("x86_64","amd64"):raise ValueError("Build bundle on Linux amd64 preparation host.")
 revision=run(["git","-C",str(ROOT),"rev-parse","HEAD"])
 if run(["git","-C",str(ROOT),"status","--porcelain"]):raise ValueError("Export requires clean source checkout.")
 images=tags(revision);model=json.loads(run(compose_files(ROOT)+["config","--format","json"]))
 source=Path(os.environ.get("KIAN_SOURCE_ROOT",""))
 for name,pin in PINS.items():
  checkout=source/name
  if run(["git","-C",str(checkout),"rev-parse","HEAD"])!=pin or run(["git","-C",str(checkout),"status","--porcelain"]):raise ValueError("Pinned frontend checkout missing, dirty or incorrect: "+name)
 run(compose_files(ROOT)+["pull","redis","rabbitmq"],capture=False)
 run(compose_files(ROOT)+["build","--pull"],capture=False,timeout=14400)
 root=root.resolve();root.mkdir(parents=True,exist_ok=False);rows={}
 for s,tag in images.items():
  service=model["services"][s];source_tag=service.get("image") or (model["name"]+"-"+s)
  image=json.loads(run(["docker","image","inspect",source_tag]))[0]
  if image["Os"]!="linux" or image["Architecture"]!="amd64":raise ValueError("Wrong image platform: "+s)
  image_id=image["Id"];run(["docker","tag",image_id,tag]);rows[s]={"tag":tag,"id":image_id}
 run(["docker","save","-o",str(root/"images.tar"),*images.values()],capture=False,timeout=14400)
 (root/"compose.offline.json").write_text(json.dumps(overlay(images),indent=2)+"\n")
 deploy=root/"deploy/staging";deploy.mkdir(parents=True)
 for name in DEPLOY_FILES:shutil.copy2(HERE/name,deploy/name)
 shutil.copy2(HERE/"offline-install.sh",root/"offline-install.sh")
 (root/"deploy").mkdir(exist_ok=True);shutil.copy2(ROOT/"deploy/Dockerfile.media-worker",root/"deploy/Dockerfile.media-worker")
 files=[p.relative_to(root).as_posix() for p in sorted(root.rglob("*")) if p.is_file() and p.name not in ("manifest.json","SHA256SUMS")]
 manifest={"schemaVersion":2,"platform":"linux/amd64","revision":revision,"frontendRevisions":PINS,"services":list(SERVICES),"images":rows,"files":files,"sha256":{n:digest(root/n) for n in files}}
 (root/"manifest.json").write_text(json.dumps(manifest,indent=2)+"\n")
 (root/"SHA256SUMS").write_text("".join(f"{digest(root/n)}  {n}\n" for n in files+["manifest.json"]))
 print("Offline bundle exported. Host OS packages, SQL Server and S3 provider are separate prerequisites.")
def load(root,apply):
 m=json.loads((root/"manifest.json").read_text());expected=verify(root,m)
 if apply:
  run(["docker","load","-i",str(root/"images.tar")],capture=False,timeout=14400)
  for s,tag in expected.items():
   row=json.loads(run(["docker","image","inspect",tag]))[0]
   if row["Id"]!=m["images"][s]["id"] or row["Os"]!="linux" or row["Architecture"]!="amd64":raise ValueError("Loaded image identity mismatch: "+s)
  print("Images loaded and verified; services were not started.")
 else:print("Offline bundle integrity and service inventory verified.")
def main():
 p=argparse.ArgumentParser();p.add_argument("action",choices=("export","verify","load"));p.add_argument("directory",type=Path);p.add_argument("--confirm",default="");a=p.parse_args()
 if a.action=="export":export(a.directory)
 else:
  if a.action=="load" and a.confirm!="KIAN-OFFLINE-LOAD":raise ValueError("Explicit confirmation required.")
  load(a.directory.resolve(),a.action=="load")
if __name__=="__main__":
 try:main()
 except (OSError,ValueError,KeyError,TypeError,subprocess.SubprocessError):
  print("Offline bundle operation failed; inspect private logs and image inventory.",file=sys.stderr);sys.exit(1)
