using Amazon.Runtime;
using Amazon.S3;

namespace Kian.InternetRadio.Api.Platform.Infrastructure;

public sealed record MediaStorageTarget(IAmazonS3 Client,PrivateMediaOptions Options);

public sealed class MediaStorageRouter : IDisposable
{
    private readonly Dictionary<string,MediaStorageTarget> targets=new(StringComparer.Ordinal);
    public MediaStorageRouter(IAmazonS3 primary,PrivateMediaOptions options,IConfiguration configuration)
    {
        targets.Add("primary",new(primary,options));
        try
        {
            foreach(var section in configuration.GetSection("Storage:Locations").GetChildren())
            {
                var code=section.Key;
                if(string.Equals(code, "primary", StringComparison.Ordinal) || code.Length is <1 or >40 || code.Any(c=>!(char.IsAsciiLetterLower(c)||char.IsAsciiDigit(c)||c=='-')))
                    throw new InvalidOperationException("Invalid storage location code.");
                if(!Uri.TryCreate(section["Endpoint"],UriKind.Absolute,out var endpoint) ||
                    !string.Equals(endpoint.Scheme, "https", StringComparison.Ordinal) || !string.IsNullOrEmpty(endpoint.UserInfo) ||
                    !string.IsNullOrEmpty(endpoint.Query) || !string.IsNullOrEmpty(endpoint.Fragment))
                    throw new InvalidOperationException("Additional storage requires a trusted HTTPS endpoint.");
                var bucket=section["Bucket"];
                var access=section["AccessKey"]; var secret=section["SecretKey"];
                if(string.IsNullOrWhiteSpace(bucket)||string.IsNullOrWhiteSpace(access)||string.IsNullOrWhiteSpace(secret))
                    throw new InvalidOperationException("Incomplete storage configuration.");
                var client=new AmazonS3Client(new BasicAWSCredentials(access,secret),new AmazonS3Config
                    { ServiceURL=endpoint.AbsoluteUri,ForcePathStyle=true,AuthenticationRegion=section["Region"]??"us-east-1" });
                targets.Add(code,new(client,new PrivateMediaOptions(bucket)));
            }
        }
        catch { Dispose(); throw; }
    }
    public IReadOnlyList<string> Codes=>targets.Keys.OrderBy(x=>x,StringComparer.Ordinal).ToArray();
    public bool Contains(string code)=>targets.ContainsKey(code);
    public MediaStorageTarget Resolve(string code)=>targets.TryGetValue(code,out var target)?target:
        throw new InvalidOperationException("Storage location is not configured.");
    public void Dispose()
    {
        foreach(var pair in targets)
            if(!string.Equals(pair.Key, "primary", StringComparison.Ordinal)) pair.Value.Client.Dispose();
    }
}
