#!/usr/bin/env python3
"""Local staging smoke checks; no credentials and no external requests."""
import json
import sys
import time
import urllib.request
import urllib.error
class NoRedirect(urllib.request.HTTPRedirectHandler):
    def redirect_request(self, req, fp, code, msg, headers, newurl):
        return None
OPENER=urllib.request.build_opener(urllib.request.ProxyHandler({}),NoRedirect())
def check(port,path,expected,service=None):
    try:
        with OPENER.open("http://127.0.0.1:"+str(port)+path,timeout=3) as r:
            if r.status!=expected:return False
            if service:
                body=r.read(4097)
                if len(body)>4096:return False
                obj=json.loads(body)
                return obj.get("status")=="ok" and obj.get("service")==service
            return True
    except urllib.error.HTTPError as exc:
        return service is None and exc.code==expected
    except (OSError,ValueError):
        return False
def main():
    targets=[(5000,"/gateway/tenants/",401,None),(3000,"/api/healthz",200,"admin"),(3001,"/api/healthz",200,"portal"),(3002,"/api/healthz",200,"learning")]
    deadline=time.monotonic()+120
    while True:
        results=[check(*target) for target in targets]
        if all(results):break
        if time.monotonic()>=deadline:break
        time.sleep(3)
    for target,ok in zip(targets,results):
        print((target[3] or "gateway authorization route")+": "+("PASS" if ok else "FAIL"))
    return 0 if all(results) else 1
if __name__=="__main__":sys.exit(main())
