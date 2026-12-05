#nullable enable
using System.Net;
using Kian.Authorization.Api;
using Kian.InternetRadio.Api.Platform.Infrastructure;

internal static class AuthorizationFixtures
{
    public static async Task RunAsync()
    {
        const string secret="synthetic_fixture_only_12345678901234567890";
        static void Assert(bool condition) { if(!condition) throw new InvalidOperationException("DRM authorization fixture failed."); }
        Assert(DrmServiceCredential.Configured(secret));
        Assert(!DrmServiceCredential.Configured(null));
        Assert(!DrmServiceCredential.Configured("short"));
        Assert(!DrmServiceCredential.Configured(new string('x',1020)));
        Assert(!DrmServiceCredential.Configured(secret+"\n"));
        Assert(DrmServiceCredential.Matches(secret,"Bearer "+secret));
        Assert(!DrmServiceCredential.Matches(secret,"Bearer "+secret+"x"));
        Assert(!DrmServiceCredential.Matches(secret,secret));
        Assert(!DrmServiceCredential.Matches(secret,"Bearer "+new string('x',1024)));
        Assert(!DrmServiceCredential.Matches(null,"Bearer "+secret));
        using var handler=new Handler(secret);
        using var client=new HttpClient(handler){BaseAddress=new Uri("https://authorization.invalid/")};
        await DrmAuthorizationTransport.EnsureAsync(client,secret,123,CancellationToken.None);
        foreach(var code in new[]{HttpStatusCode.OK,HttpStatusCode.Unauthorized,HttpStatusCode.Forbidden,HttpStatusCode.Redirect,HttpStatusCode.ServiceUnavailable})
        {
            handler.Code=code;
            await Reject<DrmVerificationUnavailableException>(()=>DrmAuthorizationTransport.EnsureAsync(client,secret,123,CancellationToken.None));
        }
        handler.Code=HttpStatusCode.NotFound;
        await Reject<DrmVerificationDeniedException>(()=>DrmAuthorizationTransport.EnsureAsync(client,secret,123,CancellationToken.None));
        var calls=handler.Calls;
        await Reject<DrmVerificationDeniedException>(()=>DrmAuthorizationTransport.EnsureAsync(client,secret,0,CancellationToken.None));
        await Reject<DrmVerificationUnavailableException>(()=>DrmAuthorizationTransport.EnsureAsync(client,null,123,CancellationToken.None));
        Assert(handler.Calls==calls);
        handler.Error=new HttpRequestException("fixture");
        await Reject<DrmVerificationUnavailableException>(()=>DrmAuthorizationTransport.EnsureAsync(client,secret,123,CancellationToken.None));
        handler.Error=new TaskCanceledException("fixture timeout");
        await Reject<DrmVerificationUnavailableException>(()=>DrmAuthorizationTransport.EnsureAsync(client,secret,123,CancellationToken.None));
        using var cancellation=new CancellationTokenSource();
        cancellation.Cancel();
        await Reject<OperationCanceledException>(()=>DrmAuthorizationTransport.EnsureAsync(client,secret,123,cancellation.Token));
        Console.WriteLine("DRM authorization contract fixtures passed.");
    }
    private static async Task Reject<T>(Func<Task> action) where T:Exception
    {
        try { await action(); } catch(T) { return; }
        throw new InvalidOperationException("Expected DRM authorization rejection.");
    }
    private sealed class Handler(string secret):HttpMessageHandler
    {
        public HttpStatusCode Code {get;set;}=HttpStatusCode.NoContent;
        public Exception? Error {get;set;}
        public int Calls {get;private set;}
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken ct)
        {
            Calls++;
            ct.ThrowIfCancellationRequested();
            if(request.Method!=HttpMethod.Get || request.RequestUri?.AbsoluteUri!="https://authorization.invalid/internal/drm/actors/123/admin" ||
                request.Headers.Authorization?.Scheme!="Bearer" || request.Headers.Authorization?.Parameter!=secret)
                throw new InvalidOperationException("Invalid authorization request.");
            if(Error is not null) throw Error;
            return Task.FromResult(new HttpResponseMessage(Code));
        }
    }
}
