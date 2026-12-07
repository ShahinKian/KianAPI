import {createClient,ApiError} from "./client";
const tenant="12345678-1234-1234-1234-123456789abc";
async function main(){
  const calls:{url:string;init:RequestInit|undefined}[]=[];
  let status=200;
  globalThis.fetch=async (input,init)=>{
    calls.push({url:String(input),init});
    return new Response(status===204?null:"[]",{status});
  };
  const c=createClient("https://example.invalid/gateway",()=>"fixture-token");
  await c.catalog(tenant,tenant,2,10);
  if(calls[0].url!=="https://example.invalid/gateway/tenants/"+tenant+"/library/centers/"+tenant+"/catalog?page=2&size=10")throw Error("catalog path");
  if(new Headers(calls[0].init?.headers).get("Authorization")!=="Bearer fixture-token"||calls[0].init?.redirect!=="error")throw Error("security headers");
  status=204;await c.markRead(tenant,tenant);
  if(calls[1].init?.method!=="PUT")throw Error("read method");
  status=409;
  try{await c.invoice(tenant,tenant);throw Error("expected error");}catch(e){if(!(e instanceof ApiError)||e.status!==409)throw e;}
  const count=calls.length;
  try{await c.course("../unsafe",tenant);throw Error("accepted invalid tenant");}catch(e){if(!(e instanceof Error)||e.message!=="Invalid GUID")throw e;}
  if(calls.length!==count)throw Error("invalid path fetched");
  try{createClient("http://example.invalid/gateway",()=>undefined);throw Error("accepted HTTP");}catch(e){if(!(e instanceof Error)||e.message!=="HTTPS required")throw e;}
  console.log("Starter SDK transport fixtures passed");
}
void main().catch(e=>{console.error(e);throw e;});
