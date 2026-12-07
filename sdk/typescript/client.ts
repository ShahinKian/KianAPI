// Dependency-free starter client; no token storage, automatic retry or refresh.
export type TokenSource = () => string | undefined | Promise<string | undefined>;
export interface InboxItem { id:string; title:string; body:string; createdUtc:string; readUtc:string|null }
export interface InboxPage { items:InboxItem[]; page:number; size:number; unreadCount:number }
export interface Bootstrap {
  contractVersion:1; tenantId:string;
  roleHints:{owner:boolean;platformAdmin:boolean};
  branding:{title:string;theme:Record<string,string>}|null;
  localization:{defaultCulture:string;culture:string;direction:string;supportedCultures:string[];timeZoneId:string;currency:string|null;calendar:string|null;configured:boolean};
  modules:Record<string,boolean>; moduleFlagsAreDeploymentHints:true; onlineCheckoutAvailable:false;
}
export class ApiError extends Error {
  constructor(public readonly status:number,public readonly requestId:string|null) {
    super("API request failed ("+status+")"); this.name="ApiError";
  }
}
export function createClient(baseUrl:string, token:TokenSource) {
  const base=new URL(baseUrl);
  if(!["https:","http:"].includes(base.protocol)||base.username||base.password||base.search||base.hash) throw new Error("Invalid API base");
  if(base.protocol==="http:"&&!["localhost","127.0.0.1","[::1]"].includes(base.hostname)) throw new Error("HTTPS required");
  const prefix=base.href.replace(/\/$/,"");
  const guid=(id:string)=>{if(!/^[0-9a-f]{8}(-[0-9a-f]{4}){3}-[0-9a-f]{12}$/i.test(id))throw new Error("Invalid GUID");return id;};
  async function request<T>(path:string,method="GET",signal?:AbortSignal):Promise<T> {
    const bearer=await token();
    if(!bearer)throw new ApiError(401,null);
    const response=await fetch(prefix+path,{method,signal,headers:{Authorization:"Bearer "+bearer,Accept:"application/json"},redirect:"error",cache:"no-store"});
    if(!response.ok)throw new ApiError(response.status,response.headers.get("x-request-id"));
    if(response.status===204)return undefined as T;
    return await response.json() as T;
  }
  return {
    bootstrap:(tenant:string,culture?:string,signal?:AbortSignal)=>request<Bootstrap>("/tenants/"+guid(tenant)+"/bootstrap"+(culture?"?"+new URLSearchParams({culture}):""),"GET",signal),
    inbox:(tenant:string,page=1,size=25,unreadOnly=false,signal?:AbortSignal)=>{
      if(!Number.isInteger(page)||page<1||page>1000||!Number.isInteger(size)||size<1||size>100)throw new Error("Invalid pagination");
      return request<InboxPage>("/tenants/"+guid(tenant)+"/notifications/?"+new URLSearchParams({page:String(page),size:String(size),unreadOnly:String(unreadOnly)}),"GET",signal);
    },
    markRead:(tenant:string,id:string,signal?:AbortSignal)=>request<void>("/tenants/"+guid(tenant)+"/notifications/"+guid(id)+"/read","PUT",signal)
  };
}
