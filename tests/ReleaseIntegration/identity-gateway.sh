#!/usr/bin/env bash
set -euo pipefail
cd "$(git rev-parse --show-toplevel)"
name="kian-identity-smoke-$RANDOM-$$"
work="$(mktemp -d)"
chmod 700 "$work"
pids=()
cleanup(){ for pid in "${pids[@]}"; do kill "$pid" 2>/dev/null || true; done; docker rm -f "$name" >/dev/null 2>&1 || true; rm -rf "$work"; }
trap cleanup EXIT
password="Aa1!$(openssl rand -hex 24)"
admin="Aa1!$(openssl rand -hex 2)" # Exactly eight characters: test the requested minimum.
mkdir -m 700 "$work/previous"
(umask 077; openssl genpkey -algorithm RSA -pkeyopt rsa_keygen_bits:2048 -out "$work/signing.pem" 2>/dev/null)
(umask 077; openssl genpkey -algorithm RSA -pkeyopt rsa_keygen_bits:2048 -out "$work/next.pem" 2>/dev/null)
openssl pkey -in "$work/next.pem" -pubout -out "$work/previous/next.pem"
echo "::add-mask::$password"; echo "::add-mask::$admin"
export MSSQL_SA_PASSWORD="$password"
docker run -d --name "$name" -e ACCEPT_EULA=Y -e MSSQL_SA_PASSWORD -e MSSQL_PID=Developer -p 127.0.0.1::1433 mcr.microsoft.com/mssql/server:2022-latest >/dev/null
ready=0
for i in $(seq 1 90); do
  if docker exec -e SQLCMDPASSWORD="$password" "$name" /opt/mssql-tools18/bin/sqlcmd -S localhost -U sa -C -b -Q 'SELECT 1' >/dev/null 2>&1; then ready=1; break; fi
  sleep 2
done
[[ "$ready" == 1 ]]
sqlport="$(docker port "$name" 1433/tcp | sed -n 's/^127\.0\.0\.1://p')"
[[ "$sqlport" =~ ^[0-9]+$ ]]
read -r authport radioport gatewayport < <(python3 -c 'import socket; s=[socket.socket() for _ in range(3)]; [x.bind(("127.0.0.1",0)) for x in s]; print(*(x.getsockname()[1] for x in s))')
export ASPNETCORE_ENVIRONMENT=Production DOTNET_ENVIRONMENT=Production
export BearerTokens__Issuer="http://127.0.0.1:$authport" BearerTokens__Audience=kian-smoke
export BearerTokens__AccessTokenExpirationMinutes=15 BearerTokens__RefreshTokenExpirationMinutes=60
export BearerTokens__AllowMultipleLoginsFromTheSameUser=false BearerTokens__AllowSignoutAllUserActiveClients=false
unset BootstrapAdmin__Password BootstrapAdmin__PhoneNumber
connection="Server=127.0.0.1,$sqlport;User ID=sa;Password=$password;Encrypt=True;TrustServerCertificate=True;Connect Timeout=10"
authdir="Kian.Microservices/Kian.Authorization/src/Kian.Authorization.Api"
radiodir="Kian.Microservices/Kian.InternetRadio/src/Kian.InternetRadio.Api"
start(){ local dir="$1" dll="$2" port="$3" db="$4"; (cd "$dir"; export ASPNETCORE_URLS="http://127.0.0.1:$port" ConnectionStrings__DefaultConnection="$connection;Database=$db"; if [[ "$dll" == Kian.Authorization.Api ]]; then export BearerTokens__SigningPrivateKeyPath="$work/signing.pem" BearerTokens__PreviousPublicKeyDirectory="$work/previous"; fi; exec dotnet "bin/Release/net10.0/$dll.dll") >"$work/$dll.log" 2>&1 & pids+=("$!"); }
wait_http(){ local url="$1"; for i in $(seq 1 90); do if curl -sS --max-time 2 -o /dev/null "$url" 2>/dev/null; then return; fi; sleep 2; done; echo "Service did not start: $url"; exit 1; }
# First start without configuration must not create an account or block startup.
start "$authdir" Kian.Authorization.Api "$authport" KianSmokeAuth
wait_http "http://127.0.0.1:$authport/internal/session/validate"
docker exec -e SQLCMDPASSWORD="$password" "$name" /opt/mssql-tools18/bin/sqlcmd -S localhost -U sa -C -b -d KianSmokeAuth -Q "IF EXISTS (SELECT 1 FROM dbo.[User]) THROW 51000, 'Unconfigured bootstrap created a user', 1;" >/dev/null
kill "${pids[0]}"
wait "${pids[0]}" || true
pids=()
# Simulate a partially seeded role table in this disposable database.
docker exec -e SQLCMDPASSWORD="$password" "$name" /opt/mssql-tools18/bin/sqlcmd -S localhost -U sa -C -b -d KianSmokeAuth -Q "DELETE FROM dbo.[Role] WHERE RoleName = 'Admin';" >/dev/null
# A subsequent configured start on the same empty database must create admin.
export BootstrapAdmin__Password="$admin" BootstrapAdmin__PhoneNumber=09120000000
start "$authdir" Kian.Authorization.Api "$authport" KianSmokeAuth
wait_http "http://127.0.0.1:$authport/internal/session/validate"
docker exec -e SQLCMDPASSWORD="$password" "$name" /opt/mssql-tools18/bin/sqlcmd -S localhost -U sa -C -b -d KianSmokeAuth -Q "IF (SELECT COUNT(*) FROM dbo.[User]) <> 1 OR NOT EXISTS (SELECT 1 FROM dbo.[User] u JOIN dbo.[UserRole] ur ON ur.UserId=u.Id JOIN dbo.[Role] r ON r.Id=ur.RoleId WHERE u.Username='admin' AND u.IsActive=1 AND r.RoleName='Admin') THROW 51000, 'Bootstrap user or role missing', 1;" >/dev/null
unset BootstrapAdmin__Password BootstrapAdmin__PhoneNumber
kill "${pids[0]}"
wait "${pids[0]}" || true
pids=()
# Restart with different bootstrap credentials: never reset an existing admin.
export BootstrapAdmin__Password="ignored-rotation-fixture" BootstrapAdmin__PhoneNumber=09120000001
start "$authdir" Kian.Authorization.Api "$authport" KianSmokeAuth
wait_http "http://127.0.0.1:$authport/internal/session/validate"
docker exec -e SQLCMDPASSWORD="$password" "$name" /opt/mssql-tools18/bin/sqlcmd -S localhost -U sa -C -b -d KianSmokeAuth -Q "IF (SELECT COUNT(*) FROM dbo.[User]) <> 1 THROW 51000, 'Bootstrap duplicated account', 1;" >/dev/null
unset BootstrapAdmin__Password BootstrapAdmin__PhoneNumber
unset BearerTokens__Issuer BearerTokens__Audience BearerTokens__AccessTokenExpirationMinutes BearerTokens__RefreshTokenExpirationMinutes BearerTokens__AllowMultipleLoginsFromTheSameUser BearerTokens__AllowSignoutAllUserActiveClients
export Authorization__InternalBaseUrl="http://127.0.0.1:$authport/" Authorization__Authority="http://127.0.0.1:$authport" Authorization__Audience=kian-smoke
start "$radiodir" Kian.InternetRadio.Api "$radioport" KianSmokeRadio
wait_http "http://127.0.0.1:$radioport/health/live"
export Downstream__AuthorizationHost=127.0.0.1 Downstream__AuthorizationPort="$authport" Downstream__RadioHost=127.0.0.1 Downstream__RadioPort="$radioport"
start Kian.ApiGateway Kian.ApiGateway "$gatewayport" KianSmokeUnused
wait_http "http://127.0.0.1:$gatewayport/gateway/tenants/"
# Keep secrets out of command arguments and logs; same client UA for all calls.
export SMOKE_GATEWAY="http://127.0.0.1:$gatewayport" SMOKE_ADMIN_PASSWORD="$admin"
python3 - <<'PY'
import os,json,urllib.request,urllib.error,base64,hmac,hashlib
base=os.environ["SMOKE_GATEWAY"]
def call(path,method="GET",body=None,token=None):
    headers={"User-Agent":"KianSmoke/1.0","Accept":"application/json"}
    if token: headers["Authorization"]="Bearer "+token
    if body is not None: headers["Content-Type"]="application/json"
    req=urllib.request.Request(base+path,data=None if body is None else json.dumps(body).encode(),headers=headers,method=method)
    try:
        with urllib.request.urlopen(req,timeout=20) as r:
            raw=r.read()
            return r.status,json.loads(raw) if raw else None
    except urllib.error.HTTPError as e:
        return e.code,None
def expect(actual,wanted,label):
    if actual!=wanted: raise SystemExit(f"{label}: expected {wanted}, got {actual}")
expect(call("/gateway/tenants/")[0],401,"anonymous tenant access")
expect(call("/gateway/Auth/login","POST",{"username":"admin","password":"invalid-smoke-password"})[0],401,"wrong password is unauthorized, not a missing route")
expect(call("/gateway/Auth/login","POST",{"username":"nonexistent-smoke-user","password":"invalid-smoke-password"})[0],401,"unknown user returns the same unauthorized status")
status,login=call("/gateway/Auth/login","POST",{"username":"admin","password":os.environ["SMOKE_ADMIN_PASSWORD"]})
expect(status,200,"real login")
access=login["accessToken"]; refresh=login["refreshToken"]
authority=os.environ["Authorization__Authority"]
with urllib.request.urlopen(authority+"/.well-known/oauth-authorization-server",timeout=10) as response:
    metadata=json.load(response)
assert metadata["issuer"]==authority and metadata["jwks_uri"]==authority+"/.well-known/jwks.json"
with urllib.request.urlopen(metadata["jwks_uri"],timeout=10) as response:
    jwks=json.load(response)["keys"]
assert len(jwks)==2 and len({k["kid"] for k in jwks})==2
assert all(set(k)=={"kty","use","alg","kid","n","e"} and k["alg"]=="RS256" and k["kty"]=="RSA" for k in jwks)
header=json.loads(base64.urlsafe_b64decode(access.split(".")[0]+"==="))
assert header["alg"]=="RS256" and header["kid"] in {k["kid"] for k in jwks}
assert json.loads(base64.urlsafe_b64decode(refresh.split(".")[0]+"==="))["alg"]=="RS256"
expect(call("/gateway/tenants/",token=refresh)[0],401,"refresh token rejected by resource server")
def b64(data): return base64.urlsafe_b64encode(data).decode().rstrip("=")
_,payload,signature=access.split(".")
tampered=access.rsplit(".",1)[0]+"."+("A" if signature[0]!="A" else "B")+signature[1:]
expect(call("/gateway/tenants/",token=tampered)[0],401,"tampered signature rejected")
# Attempt algorithm confusion using a published RSA modulus as an HMAC secret.
forged=b64(json.dumps({"alg":"HS256","kid":header["kid"],"typ":"JWT"}).encode())+"."+payload
public_modulus=next(k["n"] for k in jwks if k["kid"]==header["kid"])
forged+="."+b64(hmac.new(public_modulus.encode(),forged.encode(),hashlib.sha256).digest())
expect(call("/gateway/tenants/",token=forged)[0],401,"HS256 rejected")
expect(call("/gateway/tenants/",token=access)[0],200,"central token validation")
claims=json.loads(base64.urlsafe_b64decode(access.split(".")[1]+"==="))
actor=int(claims.get("http://schemas.xmlsoap.org/ws/2005/05/identity/claims/nameidentifier") or claims.get("nameid") or claims.get("sub"))
expect(call("/gateway/tenants/","POST",{"name":"Invalid owner","description":"","ownerUserId":-1},access)[0],400,"invalid explicit owner rejected")
status,tenant=call("/gateway/tenants/","POST",{"name":"Synthetic tenant","description":"Development smoke"},access)
expect(status,201,"tenant provisioning")
tid=tenant["publicId"]
status,members=call("/gateway/tenants/"+tid+"/members",token=access)
expect(status,200,"initial tenant membership")
assert any(m["userId"]==actor and m["tenantRole"]=="Owner" for m in members), "authenticated admin is the initial owner"
expect(call("/gateway/tenants/"+tid+"/bootstrap",token=access)[0],200,"bootstrap")
expect(call("/gateway/Auth/users")[0],401,"anonymous account listing rejected")
status,modules=call("/gateway/tenants/platform/modules",token=access)
expect(status,200,"platform setup status")
assert len(modules["modules"])==10 and all(m["database"]=="notConfigured" for m in modules["modules"])
fixture={"username":"tenant-smoke-user","firstName":"Smoke","lastName":"User","phoneNumber":"09120000002","password":"Synthetic-fixture-password"}
status,created=call("/gateway/Auth/users","POST",fixture,access)
expect(status,201,"create central normal account")
assert "password" not in created and "passwordHashed" not in created
expect(call("/gateway/Auth/users","POST",fixture,access)[0],409,"duplicate account rejected")
status,users=call("/gateway/Auth/users?search=tenant-smoke-user",token=access)
expect(status,200,"search central user")
assert len(users)==1 and users[0]["id"]==created["id"] and not users[0]["isPlatformAdmin"]
status,other=call("/gateway/Auth/login","POST",{"username":fixture["username"],"password":fixture["password"]})
expect(status,200,"created user can login")
expect(call("/gateway/Auth/users",token=other["accessToken"])[0],403,"normal account cannot list identities")
expect(call("/gateway/Auth/users","POST",fixture,other["accessToken"])[0],403,"normal account cannot create identities")
expect(call("/gateway/tenants/platform/modules",token=other["accessToken"])[0],403,"normal account cannot inspect platform modules")
# Entitlements are stored on the base tenant, not inferred from installed module databases.
expect(call("/gateway/tenants/","POST",{"name":"Invalid dependencies","description":"","modules":["media"]},access)[0],400,"invalid module dependencies rejected")
status,restricted=call("/gateway/tenants/","POST",{"name":"Restricted tenant","description":"","ownerUserId":created["id"],"modules":[]},access)
expect(status,201,"create tenant with explicit empty module grant")
rid=restricted["publicId"]
status,grant=call("/gateway/tenants/"+rid+"/module-access/",token=access)
expect(status,200,"platform admin reads module grants")
assert grant["configured"] is True and grant["modules"] == []
expect(call("/gateway/tenants/"+rid+"/module-access/",token=other["accessToken"])[0],403,"tenant owner cannot inspect admin grants")
expect(call("/gateway/tenants/"+rid+"/module-access/","PUT",{"modules":["library"]},other["accessToken"])[0],403,"tenant owner cannot self-grant modules")
status,boot=call("/gateway/tenants/"+rid+"/bootstrap",token=other["accessToken"])
expect(status,200,"restricted owner can still bootstrap")
assert boot["entitlements"]["library"] is False
status,center=call("/gateway/tenants/"+rid+"/centers","POST",{"name":"Restricted center","description":"","vodType":10},access)
expect(status,201,"admin creates center for restricted tenant")
catalog="/gateway/tenants/"+rid+"/centers/"+center["publicId"]+"/catalog"
expect(call(catalog,token=other["accessToken"])[0],404,"disabled module blocks direct tenant endpoint")
expect(call("/gateway/tenants/"+rid+"/module-access/","PUT",{"modules":["library"]},access)[0],204,"admin updates module grants")
expect(call(catalog,token=other["accessToken"])[0],200,"granted module restores tenant catalog access")
status,boot=call("/gateway/tenants/"+rid+"/bootstrap",token=other["accessToken"])
expect(status,200,"bootstrap reflects changed grant")
assert boot["entitlements"]["library"] is True


status,rotated=call("/gateway/Auth/refreshToken","POST",{"refreshToken":refresh})
expect(status,200,"refresh")
expect(call("/gateway/tenants/",token=access)[0],401,"old access revoked")
access=rotated["accessToken"]; refresh=rotated["refreshToken"]
expect(call("/gateway/tenants/",token=access)[0],200,"rotated access")
expect(call("/gateway/Auth/logout","POST",{"refreshToken":refresh},access)[0],200,"logout")
expect(call("/gateway/tenants/",token=access)[0],401,"logout revoked access")
print("Identity/gateway smoke passed")
PY
