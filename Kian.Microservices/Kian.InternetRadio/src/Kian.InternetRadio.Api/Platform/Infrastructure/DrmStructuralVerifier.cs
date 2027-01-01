#nullable enable
using Kian.InternetRadio.DataAccess.Platform;

namespace Kian.InternetRadio.Api.Platform.Infrastructure;

// A bounded, opt-in structural gate. Provider/CDN trust and actual ciphertext verification are separate.
public sealed class DrmStructuralVerifier(IDrmLicenseProvider provider)
{
    private static readonly SemaphoreSlim Slots=new(2,2);
    public sealed record Evidence(int Version,int ArtifactCount,long ByteCount);
    public const int CurrentVersion=1;
    public async Task<Evidence> VerifyAsync(DrmPackage package,string digest,CancellationToken ct,bool background=false,Func<int,int,Task>? progress=null)
    {
        if(!await Slots.WaitAsync(0,ct)) throw new DrmVerificationBusyException();
        try
        {
            using var timeout=CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(background?TimeSpan.FromMinutes(30):TimeSpan.FromSeconds(60));
            var token=timeout.Token;
            var inventory=await provider.FetchInventoryAsync(package,digest,token);
            DrmInventoryValidator.Check(inventory,package.TenantId,package.AssetId,package.ProviderPackageRef,package.Scheme,digest);
            ValidateInventoryBudget(package,inventory.Artifacts,background);
            int fetched=0;
            var bindings=new List<DrmInventoryValidator.ManifestBinding>();
            var init=new Dictionary<string,DrmInitValidator.BoundInitialization>(StringComparer.Ordinal);
            var used=new HashSet<string>(StringComparer.Ordinal);
            foreach(var entry in inventory.Artifacts.Where(x=>x.Kind is "dash" or "hls"))
            {
                token.ThrowIfCancellationRequested();
                var bytes=await Fetch(entry);
                var refs=string.Equals(entry.Kind, "dash", StringComparison.Ordinal)?DrmInventoryValidator.ValidateDash(bytes,inventory,bindings):
                    DrmInventoryValidator.ValidateHls(bytes,inventory,bindings);
                used.UnionWith(refs);
                if(bindings.Count>8192) throw new InvalidDataException("Manifest reference budget exceeded.");
            }
            if(!used.SetEquals(inventory.Artifacts.Where(x=>x.Kind is "init" or "fragment").Select(x=>x.Id)))
                throw new InvalidDataException("Unreferenced media artifact.");
            foreach(var entry in inventory.Artifacts.Where(x=>string.Equals(x.Kind, "init", StringComparison.Ordinal)))
            {
                token.ThrowIfCancellationRequested();
                var bytes=await Fetch(entry);
                init.Add(entry.Id,DrmInitValidator.BindInitialization(bytes,package.Scheme,package.Widevine,package.PlayReady));
            }
            await VerifyFragmentsAsync(inventory.Artifacts,bindings,init,Fetch,token);
            token.ThrowIfCancellationRequested();
            return new Evidence(CurrentVersion,inventory.Artifacts.Length,inventory.Artifacts.Sum(x=>(long)x.Length));
            async Task<byte[]> Fetch(DrmArtifactEntry entry)
            {
                var bytes=await provider.FetchArtifactAsync(package,digest,entry.Id,entry.Sha256,token);
                DrmInventoryValidator.CheckArtifact(entry,bytes);
                fetched++;
                token.ThrowIfCancellationRequested();
                if(progress is not null) await progress(fetched,inventory.Artifacts.Length);
                token.ThrowIfCancellationRequested();
                return bytes;
            }
        }
        finally { Slots.Release(); }
    }

    private static async Task VerifyFragmentsAsync(DrmArtifactEntry[] artifacts,List<DrmInventoryValidator.ManifestBinding> bindings,Dictionary<string,DrmInitValidator.BoundInitialization> init,Func<DrmArtifactEntry,Task<byte[]>> fetch,CancellationToken token)
    {
        // In this conservative profile a fragment may be shared only with the same init.
        var links=bindings.GroupBy(x=>x.FragmentId,StringComparer.Ordinal).ToDictionary(x=>x.Key,x=>x.ToArray(),StringComparer.Ordinal);
        foreach(var entry in artifacts.Where(x=>string.Equals(x.Kind, "fragment", StringComparison.Ordinal)))
        {
            token.ThrowIfCancellationRequested();
            if(!links.TryGetValue(entry.Id,out var refs) || refs.Select(x=>x.InitId).Distinct(StringComparer.Ordinal).Count()!=1)
                throw new InvalidDataException("Ambiguous fragment initialization.");
            var track=init[refs[0].InitId];
            // Narrow bridge contract: skd identity is exactly the hexadecimal tenc KID.
            if(refs.Any(link=>link.KeyId!=null && track.Tracks.Any(t=>!string.Equals(t.Kid,link.KeyId,StringComparison.OrdinalIgnoreCase))))
                throw new InvalidDataException("FairPlay key identity mismatch.");
            var bytes=await fetch(entry);
            DrmInitValidator.ValidateBoundFragment(bytes,track);
        }
    }

    private static void ValidateInventoryBudget(DrmPackage package,DrmArtifactEntry[] artifacts,bool background)
    {
        if(artifacts.Length>(background?4096:128) || artifacts.Sum(x=>(long)x.Length)>(background?8L*1024*1024*1024:128L*1024*1024))
            throw new InvalidDataException("Structural verification budget exceeded.");
        if((package.Widevine || package.PlayReady) && !artifacts.Any(x=>string.Equals(x.Kind, "dash", StringComparison.Ordinal)) ||
            package.FairPlay && !artifacts.Any(x=>string.Equals(x.Kind, "hls", StringComparison.Ordinal)))
            throw new InvalidDataException("Required manifest missing.");
    }
}
