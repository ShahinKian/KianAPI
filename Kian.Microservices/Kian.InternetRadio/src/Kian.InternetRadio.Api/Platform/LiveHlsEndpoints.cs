#nullable enable
using System.Security.Claims;
using System.Text;
using System.Text.RegularExpressions;
using Kian.InternetRadio.Api.Tenancy;
using Kian.InternetRadio.DataAccess.Platform;

namespace Kian.InternetRadio.Api.Platform;

internal static partial class LiveHlsEndpoints
{
    [GeneratedRegex(@"^[A-Za-z0-9_-]{1,100}\.(m3u8|ts|mp4|m4s)$",RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture, 1000)]
    private static partial Regex ResourceName();
    [GeneratedRegex("URI=\"([A-Za-z0-9_-]{1,100}\\.(?:m3u8|ts|mp4|m4s))\"",RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture, 1000)]
    private static partial Regex UriAttribute();
    internal static bool ValidName(string name)=>ResourceName().IsMatch(name);
    internal static void Map(RouteGroupBuilder group)
    {
        group.MapGet("/channels/{channel:guid}/audience/sessions/{session:guid}/hls/{resource}",Read);
    }
    // Standard HLS only: reject arbitrary origins, paths, query strings, encryption keys and LL-HLS tags.
    internal static string? Rewrite(string manifest,bool lowLatency=false,bool blockingReload=false)
    {
        if(manifest.Length>262144 || manifest.Contains('\0'))return null;
        var lines=manifest.Replace("\r\n","\n").Split('\n');
        if(lines.Length==0 || !string.Equals(lines[0], "#EXTM3U", StringComparison.Ordinal))return null;
        var output=new StringBuilder();
        foreach(var raw in lines)
        {
            var line=raw.Trim();
            if(line.Length==0){output.AppendLine();continue;}
            if(line.StartsWith('#'))
            {
                var colon=line.IndexOf(':');
                var tag=colon<0?line:line[..colon];
                var llTag=tag is "#EXT-X-PART" or "#EXT-X-PART-INF" or "#EXT-X-PRELOAD-HINT" or "#EXT-X-SERVER-CONTROL";
                if(llTag && !lowLatency)return null;
                if(!llTag && tag is not ("#EXTM3U" or "#EXT-X-VERSION" or "#EXT-X-TARGETDURATION" or "#EXT-X-MEDIA-SEQUENCE" or
                    "#EXT-X-DISCONTINUITY-SEQUENCE" or "#EXT-X-DISCONTINUITY" or "#EXT-X-INDEPENDENT-SEGMENTS" or
                    "#EXT-X-ENDLIST" or "#EXT-X-PLAYLIST-TYPE" or "#EXTINF" or "#EXT-X-PROGRAM-DATE-TIME" or
                    "#EXT-X-MAP" or "#EXT-X-MEDIA" or "#EXT-X-STREAM-INF" or "#EXT-X-GAP"))return null;
                // Blocking reload and delta updates require a separate bounded transport implementation.
                if(string.Equals(tag, "#EXT-X-SERVER-CONTROL", StringComparison.Ordinal))
                {
                    if(!blockingReload && line.Contains("CAN-BLOCK-RELOAD=YES",StringComparison.Ordinal))return null;
                    // Do not advertise delta updates: the gateway does not forward _HLS_skip.
                    var attributes=line[(colon+1)..].Split(',');
                    if(colon<0 || attributes.Any(x=>x.Contains('"')))return null;
                    line=tag+":"+string.Join(",",attributes.Where(x=>!x.StartsWith("CAN-SKIP-",StringComparison.Ordinal)));
                }
                if(llTag && (line.Contains("BYTERANGE",StringComparison.OrdinalIgnoreCase) || line.Contains("URI=",StringComparison.OrdinalIgnoreCase) && tag is not ("#EXT-X-PART" or "#EXT-X-PRELOAD-HINT")))return null;
                if(tag is "#EXT-X-MAP" or "#EXT-X-MEDIA" or "#EXT-X-PART" or "#EXT-X-PRELOAD-HINT")
                {
                    var match=UriAttribute().Match(line);
                    if(!match.Success || (match.Index>0 && line[match.Index-1] is not (':' or ',')) ||
                        (match.Index+match.Length<line.Length && line[match.Index+match.Length]!=',') ||
                        line.IndexOf("URI=",StringComparison.OrdinalIgnoreCase)!=match.Index ||
                        line.IndexOf("URI=",match.Index+match.Length,StringComparison.OrdinalIgnoreCase)>=0)return null;
                }
                else if(line.Contains("URI=",StringComparison.OrdinalIgnoreCase))return null;
                output.AppendLine(line);
            }
            else
            {
                if(!ValidName(line))return null;
                output.AppendLine(line);
            }
        }
        // Every allowed relative URI resolves within the same authenticated session route.
        return output.ToString();
    }
    private static async Task<IResult> Read(Guid tenant,Guid channel,Guid session,string resource,StreamingDbContext db,TenantAccess access,
        ClaimsPrincipal user,HttpContext http,IConfiguration config,CancellationToken ct)
    {
        http.Response.Headers.CacheControl="private, no-store";
        if(!config.GetValue<bool>("LiveStreaming:Hls:Enabled"))return Results.NotFound();
        var budget=http.RequestServices.GetService<LiveHlsBudget>();
        if(budget is null)return Results.StatusCode(503);
        if(!budget.TryEnter())
        {
            http.Response.Headers.RetryAfter="1";
            return Results.StatusCode(429);
        }
        try
        {
            var result=await Fetch(tenant,channel,session,resource,db,access,user,http,config,ct);
            return new BudgetedResult(result,budget);
        }
        catch {budget.Exit();throw;}
    }
    private sealed class BudgetedResult(IResult inner,LiveHlsBudget budget):IResult
    {
        public async Task ExecuteAsync(HttpContext httpContext)
        {
            try{await inner.ExecuteAsync(httpContext);}
            finally{budget.Exit();}
        }
    }
    // Only canonical LL-HLS blocking reload parameters are accepted; no arbitrary query forwarding.
    internal static string? ReloadQuery(IQueryCollection query,bool enabled,bool manifest)
    {
        if(query.Count==0)return "";
        if(!enabled || !manifest || query.Count>2)return null;
        if(!query.TryGetValue("_HLS_msn",out var msn) || msn.Count!=1 ||
            !CanonicalNumber(msn[0],long.MaxValue))return null;
        var result="_HLS_msn="+msn[0];
        if(query.TryGetValue("_HLS_part",out var part))
        {
            if(part.Count!=1 || !CanonicalNumber(part[0],int.MaxValue))return null;
            result+="&_HLS_part="+part[0];
        }
        if(query.Count!=(query.ContainsKey("_HLS_part")?2:1))return null;
        return result;
    }
    private static bool CanonicalNumber(string? value,long maximum)=>
        value is {Length:>0 and <=19} && (value.Length==1 || value[0]!='0') &&
        value.All(char.IsAsciiDigit) && long.TryParse(value,System.Globalization.NumberStyles.None,
            System.Globalization.CultureInfo.InvariantCulture,out var number) && number<=maximum;
    private static HttpRequestMessage? CreateCookieCheck(HttpRequestMessage original,HttpResponseMessage response)
    {
        var uri=original.RequestUri!;
        var location=response.Headers.Location;
        var cookieQuery=uri.Query.Length==0?"cookieCheck=1":uri.Query[1..]+"&cookieCheck=1";
        if(location is null || location.IsAbsoluteUri ||
            !string.Equals(location.OriginalString, uri.AbsolutePath+"?"+cookieQuery, StringComparison.Ordinal) ||
            !response.Headers.TryGetValues("Set-Cookie",out var values))return null;
        var cookies=new System.Net.CookieContainer();
        try
        {
            foreach(var value in values)cookies.SetCookies(uri,value);
        }
        catch(System.Net.CookieException){return null;}
        var target=new UriBuilder(uri){Query=cookieQuery}.Uri;
        var header=cookies.GetCookieHeader(target);
        if(string.IsNullOrEmpty(header))return null;
        var retry=new HttpRequestMessage(HttpMethod.Get,target);
        retry.Headers.Authorization=original.Headers.Authorization;
        retry.Headers.TryAddWithoutValidation("Cookie",header);
        return retry;
    }
    private static async Task<IResult> Fetch(Guid tenant,Guid channel,Guid session,string resource,StreamingDbContext db,TenantAccess access,
        ClaimsPrincipal user,HttpContext http,IConfiguration config,CancellationToken ct)
    {
        http.Response.Headers.CacheControl="private, no-store";
        if(!config.GetValue<bool>("LiveStreaming:Hls:Enabled"))return Results.NotFound();
        if(!ValidName(resource) || http.Request.Headers.ContainsKey("Range"))return Results.BadRequest();
        var lowLatency=config.GetValue<bool>("LiveStreaming:Hls:LowLatencyEnabled");
        var blocking=config.GetValue<bool>("LiveStreaming:Hls:BlockingReloadEnabled") && lowLatency;
        var query=ReloadQuery(http.Request.Query,blocking,resource.EndsWith(".m3u8",StringComparison.Ordinal));
        if(query is null)return Results.BadRequest();
        var grant=await LiveAudienceEndpoints.AuthorizeAsync(tenant,channel,session,db,access,user,http,ct);
        if(grant is null)return Results.NotFound();
        var (root,secret)=ReadOrigin(config);
        if(root is null || secret is null)return Results.StatusCode(503);
        var clientFactory=http.RequestServices.GetService<IHttpClientFactory>();
        if(clientFactory is null)return Results.StatusCode(503);
        using var client=clientFactory.CreateClient("live-hls");
        using var request=new HttpRequestMessage(HttpMethod.Get,new Uri(root,$"live/{tenant:N}/{channel:N}/{grant.SourceId:N}/{resource}"+(query.Length==0?"":"?"+query)));
        request.Headers.Authorization=new System.Net.Http.Headers.AuthenticationHeaderValue("Basic",
            Convert.ToBase64String(Encoding.ASCII.GetBytes("kian-reader:"+secret)));
        using var timeout=CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(query.Length==0?5:10));
        try
        {
            using var initial=await client.SendAsync(request,HttpCompletionOption.ResponseHeadersRead,timeout.Token);
            // MediaMTX requires a cookie-check handshake. Never follow arbitrary redirects or share cookies.
            using var retry=initial.StatusCode==System.Net.HttpStatusCode.Found
                ? CreateCookieCheck(request,initial):null;
            using var negotiated=retry is null?null:
                await client.SendAsync(retry,HttpCompletionOption.ResponseHeadersRead,timeout.Token);
            var response=negotiated??initial;
            if(!response.IsSuccessStatusCode || response.StatusCode!=System.Net.HttpStatusCode.OK)return Results.StatusCode(503);
            var manifest=resource.EndsWith(".m3u8",StringComparison.Ordinal);
            var bytes=await ReadBoundedAsync(response,manifest,timeout.Token);
            if(bytes is null)return Results.StatusCode(502);
            var final=await LiveAudienceEndpoints.AuthorizeAsync(tenant,channel,session,db,access,user,http,ct);
            if(final is null || final.PublisherId!=grant.PublisherId || final.SourceId!=grant.SourceId)return Results.NotFound();
            return Deliver(bytes,resource,manifest,lowLatency,blocking);
        }
        catch(Exception ex) when(!ct.IsCancellationRequested && ex is HttpRequestException or OperationCanceledException or IOException or DecoderFallbackException)
        {return Results.StatusCode(503);}
    }

    private static (Uri? Root,string? Secret) ReadOrigin(IConfiguration config)
    {
        var origin=config["LiveStreaming:Hls:Origin"];
        var secret=config["LiveStreaming:Hls:OriginSecret"];
        if(!Uri.TryCreate(origin,UriKind.Absolute,out var root) || !string.Equals(root.Scheme, "https", StringComparison.Ordinal) ||
            !string.Equals(root.AbsolutePath, "/", StringComparison.Ordinal) || root.UserInfo.Length!=0 || root.Query.Length!=0 || root.Fragment.Length!=0 ||
            secret is not {Length:64} || !secret.All(char.IsAsciiHexDigit))return (null,null);
        return (root,secret);
    }

    private static IResult Deliver(byte[] bytes,string resource,bool manifest,bool lowLatency,bool blocking)
    {
        if(manifest)
        {
            var rewritten=Rewrite(new UTF8Encoding(false,true).GetString(bytes),lowLatency,blocking);
            return rewritten is null?Results.StatusCode(502):Results.Text(rewritten,"application/vnd.apple.mpegurl");
        }
        return Results.Bytes(bytes,resource.EndsWith(".ts",StringComparison.Ordinal)?"video/mp2t":"video/mp4");
    }

    private static async Task<byte[]?> ReadBoundedAsync(HttpResponseMessage response,bool manifest,CancellationToken ct)
    {
        var limit=manifest?262144:16*1024*1024;
        if(response.Content.Headers.ContentLength>limit)return null;
        using var stream=await response.Content.ReadAsStreamAsync(ct);
        using var buffer=new MemoryStream(response.Content.Headers.ContentLength is long length && length>0?(int)length:32768);
        var chunk=new byte[32768];
        int read;
        while((read=await stream.ReadAsync(chunk.AsMemory(),ct))!=0)
        {
            if(buffer.Length+read>limit)return null;
            await buffer.WriteAsync(chunk.AsMemory(0,read),ct);
        }
        if(buffer.Length==0)return null;
        return buffer.ToArray();
    }
}
