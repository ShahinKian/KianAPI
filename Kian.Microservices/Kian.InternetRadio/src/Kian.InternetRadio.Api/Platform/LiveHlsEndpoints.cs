#nullable enable
using System.Security.Claims;
using System.Text;
using System.Text.RegularExpressions;
using Kian.InternetRadio.Api.Tenancy;
using Kian.InternetRadio.DataAccess.Platform;

namespace Kian.InternetRadio.Api.Platform;

internal static partial class LiveHlsEndpoints
{
    [GeneratedRegex(@"^[A-Za-z0-9_-]{1,100}\.(m3u8|ts|mp4|m4s)$",RegexOptions.CultureInvariant)]
    private static partial Regex ResourceName();
    [GeneratedRegex("URI=\"([A-Za-z0-9_-]{1,100}\\.(?:m3u8|ts|mp4|m4s))\"",RegexOptions.CultureInvariant)]
    private static partial Regex UriAttribute();
    internal static bool ValidName(string name)=>ResourceName().IsMatch(name);
    internal static void Map(RouteGroupBuilder group)
    {
        group.MapGet("/channels/{channel:guid}/audience/sessions/{session:guid}/hls/{resource}",Read);
    }
    // Standard HLS only: reject arbitrary origins, paths, query strings, encryption keys and LL-HLS tags.
    internal static string? Rewrite(string manifest)
    {
        if(!manifest.StartsWith("#EXTM3U",StringComparison.Ordinal) || manifest.Length>262144)return null;
        var output=new StringBuilder();
        foreach(var raw in manifest.Replace("\r\n","\n").Split('\n'))
        {
            var line=raw.Trim();
            if(line.Length==0){output.AppendLine();continue;}
            if(line.StartsWith('#'))
            {
                if(line.StartsWith("#EXT-X-KEY",StringComparison.Ordinal) || line.StartsWith("#EXT-X-SESSION-KEY",StringComparison.Ordinal) ||
                    line.StartsWith("#EXT-X-PART",StringComparison.Ordinal) || line.StartsWith("#EXT-X-PRELOAD-HINT",StringComparison.Ordinal) ||
                    line.StartsWith("#EXT-X-SERVER-CONTROL",StringComparison.Ordinal) || line.StartsWith("#EXT-X-RENDITION-REPORT",StringComparison.Ordinal) ||
                    line.StartsWith("#EXT-X-DEFINE",StringComparison.Ordinal) || line.StartsWith("#EXT-X-CONTENT-STEERING",StringComparison.Ordinal))return null;
                if(line.Contains("URI=",StringComparison.OrdinalIgnoreCase))
                {
                    if(!line.StartsWith("#EXT-X-MAP:",StringComparison.Ordinal) && !line.StartsWith("#EXT-X-MEDIA:",StringComparison.Ordinal))return null;
                    var match=UriAttribute().Match(line);
                    if(!match.Success || line.IndexOf("URI=",StringComparison.OrdinalIgnoreCase)!=match.Index ||
                        line.IndexOf("URI=",match.Index+match.Length,StringComparison.OrdinalIgnoreCase)>=0)return null;
                }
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
        if(!ValidName(resource) || http.Request.QueryString.HasValue || http.Request.Headers.ContainsKey("Range"))return Results.BadRequest();
        var grant=await LiveAudienceEndpoints.AuthorizeAsync(tenant,channel,session,db,access,user,http,ct);
        if(grant is null)return Results.NotFound();
        var origin=config["LiveStreaming:Hls:Origin"];
        var secret=config["LiveStreaming:Hls:OriginSecret"];
        if(!Uri.TryCreate(origin,UriKind.Absolute,out var root) || root.Scheme!="https" ||
            root.AbsolutePath!="/" || root.UserInfo.Length!=0 || root.Query.Length!=0 || root.Fragment.Length!=0 ||
            secret is not {Length:64} || !secret.All(char.IsAsciiHexDigit))return Results.StatusCode(503);
        var clientFactory=http.RequestServices.GetService<IHttpClientFactory>();
        if(clientFactory is null)return Results.StatusCode(503);
        using var client=clientFactory.CreateClient("live-hls");
        using var request=new HttpRequestMessage(HttpMethod.Get,new Uri(root,$"live/{tenant:N}/{channel:N}/{grant.SourceId:N}/{resource}"));
        request.Headers.Authorization=new System.Net.Http.Headers.AuthenticationHeaderValue("Basic",
            Convert.ToBase64String(Encoding.ASCII.GetBytes("kian-reader:"+secret)));
        using var timeout=CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(5));
        try
        {
            using var response=await client.SendAsync(request,HttpCompletionOption.ResponseHeadersRead,timeout.Token);
            if(!response.IsSuccessStatusCode || response.StatusCode!=System.Net.HttpStatusCode.OK)return Results.StatusCode(503);
            var manifest=resource.EndsWith(".m3u8",StringComparison.Ordinal);
            var limit=manifest?262144:16*1024*1024;
            if(response.Content.Headers.ContentLength>limit)return Results.StatusCode(502);
            using var stream=await response.Content.ReadAsStreamAsync(timeout.Token);
            using var buffer=new MemoryStream();
            var chunk=new byte[32768];
            int read;
            while((read=await stream.ReadAsync(chunk.AsMemory(),timeout.Token))!=0)
            {
                if(buffer.Length+read>limit)return Results.StatusCode(502);
                buffer.Write(chunk,0,read);
            }
            if(buffer.Length==0)return Results.StatusCode(502);
            var final=await LiveAudienceEndpoints.AuthorizeAsync(tenant,channel,session,db,access,user,http,ct);
            if(final is null || final.PublisherId!=grant.PublisherId || final.SourceId!=grant.SourceId)return Results.NotFound();
            var bytes=buffer.ToArray();
            if(manifest)
            {
                var rewritten=Rewrite(new UTF8Encoding(false,true).GetString(bytes));
                return rewritten is null?Results.StatusCode(502):Results.Text(rewritten,"application/vnd.apple.mpegurl");
            }
            return Results.Bytes(bytes,resource.EndsWith(".ts",StringComparison.Ordinal)?"video/mp2t":"video/mp4");
        }
        catch(Exception ex) when(!ct.IsCancellationRequested && ex is HttpRequestException or OperationCanceledException or IOException or DecoderFallbackException)
        {return Results.StatusCode(503);}
    }
}
