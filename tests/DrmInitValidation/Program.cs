using Kian.InternetRadio.DataAccess.Platform;
using System.Security.Cryptography;
using System.Buffers.Binary;
using System.Text;
using Kian.InternetRadio.Api.Platform.Infrastructure;

static byte[] Join(params byte[][] arrays)=>arrays.SelectMany(x=>x).ToArray();
static byte[] U(uint value) { var b=new byte[4]; BinaryPrimitives.WriteUInt32BigEndian(b,value); return b; }
static byte[] Box(string type,params byte[][] parts)
{
    var body=Join(parts); return Join(U((uint)(8+body.Length)),Encoding.ASCII.GetBytes(type),body);
}
static byte[] Init(string scheme="cenc",bool clear=false,bool zeroKid=false,bool badPssh=false)
{
    var tenc=new byte[24]; tenc[6]=1; tenc[7]=8; tenc[8]=(byte)(zeroKid?0:1);
    if(scheme=="cbcs") { tenc[0]=1; tenc[5]=0x19; tenc[7]=16; }
    var sinf=Box("sinf",Box("frma",Encoding.ASCII.GetBytes("avc1")),
        Box("schm",U(0),Encoding.ASCII.GetBytes(scheme),U(0x10000)),Box("schi",Box("tenc",tenc)));
    var sample=Box(clear?"avc1":"encv",new byte[78],sinf);
    var pssh=new byte[24]; pssh[4]=1; if(badPssh) pssh[23]=1;
    return Join(Box("ftyp",Encoding.ASCII.GetBytes("isom"),U(0)),
        Box("moov",Box("pssh",pssh),Box("trak",Box("mdia",
            Box("hdlr",new byte[8],Encoding.ASCII.GetBytes("vide")),
            Box("minf",Box("stbl",Box("stsd",U(0),U(1),sample)))))));
}
static void Reject(byte[] data,string scheme)
{
    try { DrmInitValidator.Validate(data,scheme); }
    catch(InvalidDataException) { return; }
    throw new Exception("Invalid fixture accepted.");
}
foreach(var scheme in new[]{"cenc","cbcs"})
{
    var result=DrmInitValidator.Validate(Init(scheme),scheme);
    if(result.ProtectedEntries!=1 || result.PsshCount!=1) throw new Exception("Invalid evidence.");
}
Reject(Init(clear:true),"cenc");
Reject(Init(zeroKid:true),"cenc");
Reject(Init(badPssh:true),"cenc");
Reject(Init("cbcs"),"cenc");
Reject(Init()[..^1],"cenc");
Reject(new byte[8],"cenc");
Reject(new byte[4194305],"cenc");
Console.WriteLine("DRM initialization validation fixtures passed.");

static byte[] Fragment(bool badCount=false,bool badOffset=false,bool missingEncryption=false,bool badSize=false)
{
    var tfhd=Box("tfhd",U(0x20000),U(1));
    var trun=Box("trun",U(0),U(1));
    var senc=Box("senc",U(0),U(badCount?2u:1u),new byte[8]);
    var saiz=Box("saiz",U(0),new byte[]{(byte)(badSize?16:8)},U(1));
    var mfhd=Box("mfhd",U(0),U(1));
    uint offset=(uint)(8+mfhd.Length+8+tfhd.Length+trun.Length+16);
    var saio=Box("saio",U(0),U(1),U(badOffset?offset+1:offset));
    return Join(Box("moof",mfhd,Box("traf",tfhd,trun,missingEncryption?Array.Empty<byte>():senc,saiz,saio)),Box("mdat",new byte[32]));
}
static void RejectFragment(byte[] data)
{
    try { DrmInitValidator.ValidateFragment(data,8); }
    catch(InvalidDataException) { return; }
    throw new Exception("Invalid fragment accepted.");
}
var fragment=DrmInitValidator.ValidateFragment(Fragment(),8);
if(fragment.Tracks!=1 || fragment.Samples!=1) throw new Exception("Invalid fragment evidence.");
RejectFragment(Fragment(badCount:true));
RejectFragment(Fragment(badOffset:true));
RejectFragment(Fragment(missingEncryption:true));
RejectFragment(Fragment(badSize:true));
RejectFragment(Fragment()[..^1]);
Console.WriteLine("DRM fragment validation fixtures passed.");

static void RejectInventory(Action action)
{
    try { action(); }
    catch(InvalidDataException) { return; }
    catch(System.Xml.XmlException) { return; }
    throw new Exception("Invalid inventory or manifest accepted.");
}
var tenant=Guid.NewGuid(); var asset=Guid.NewGuid();
var hash=new string('A',64);
var inv=new DrmArtifactInventory(tenant,asset,"pkg","cbcs",new[]{
    new DrmArtifactEntry("init","init",hash,1),new DrmArtifactEntry("seg","fragment",hash,1),
    new DrmArtifactEntry("dash","dash",hash,1),new DrmArtifactEntry("hls","hls",hash,1)});
var digest=DrmInventoryValidator.Digest(inv);
DrmInventoryValidator.Check(inv,tenant,asset,"pkg","cbcs",digest);
if(DrmInventoryValidator.Digest(inv with {Artifacts=inv.Artifacts.Reverse().ToArray()})!=digest) throw new Exception("Noncanonical digest.");
RejectInventory(()=>DrmInventoryValidator.Check(inv,Guid.NewGuid(),asset,"pkg","cbcs",digest));
RejectInventory(()=>DrmInventoryValidator.Check(inv with {Artifacts=inv.Artifacts.Select(x=>x with {Length=2}).ToArray()},tenant,asset,"pkg","cbcs",digest));
RejectInventory(()=>DrmInventoryValidator.Digest(inv with {Artifacts=inv.Artifacts.Append(inv.Artifacts[0]).ToArray()}));
RejectInventory(()=>DrmInventoryValidator.CheckArtifact(inv.Artifacts[0],new byte[]{0}));
var mpd="<MPD xmlns=\"urn:mpeg:dash:schema:mpd:2011\" type=\"static\"><Period><AdaptationSet><ContentProtection schemeIdUri=\"urn:mpeg:dash:mp4protection:2011\" value=\"cbcs\"/><Representation><SegmentList><Initialization sourceURL=\"init\"/><SegmentURL media=\"seg\"/></SegmentList></Representation></AdaptationSet></Period></MPD>";
if(DrmInventoryValidator.ValidateDash(Encoding.UTF8.GetBytes(mpd),inv).Count!=2) throw new Exception("DASH coverage.");
RejectInventory(()=>DrmInventoryValidator.ValidateDash(Encoding.UTF8.GetBytes(mpd.Replace("media=\"seg\"","media=\"https://example.com/clear\"")),inv));
RejectInventory(()=>DrmInventoryValidator.ValidateDash(Encoding.UTF8.GetBytes(mpd.Replace("value=\"cbcs\"","value=\"cenc\"")),inv));
RejectInventory(()=>DrmInventoryValidator.ValidateDash(Encoding.UTF8.GetBytes("<!DOCTYPE MPD [<!ENTITY x SYSTEM 'file:///etc/passwd'>]>"+mpd),inv));
var hls="#EXTM3U\n#EXT-X-KEY:METHOD=SAMPLE-AES,URI=\"skd://key\",KEYFORMAT=\"com.apple.streamingkeydelivery\"\n#EXT-X-MAP:URI=\"init\"\n#EXTINF:4.0,\nseg\n#EXT-X-ENDLIST\n";
if(DrmInventoryValidator.ValidateHls(Encoding.UTF8.GetBytes(hls),inv).Count!=2) throw new Exception("HLS coverage.");
RejectInventory(()=>DrmInventoryValidator.ValidateHls(Encoding.UTF8.GetBytes(hls.Replace("METHOD=SAMPLE-AES","METHOD=NONE")),inv));
RejectInventory(()=>DrmInventoryValidator.ValidateHls(Encoding.UTF8.GetBytes(hls.Replace("\nseg\n","\n../seg\n")),inv));
RejectInventory(()=>DrmInventoryValidator.ValidateHls(Encoding.UTF8.GetBytes(hls.Replace("#EXT-X-ENDLIST","")),inv));
Console.WriteLine("DRM inventory and manifest fixtures passed.");

static byte[] BoundInit(bool wrongKid=false)
{
    var tenc=new byte[24]; tenc[6]=1; tenc[7]=8; tenc[8]=1;
    var kid=new byte[16]; kid[0]=(byte)(wrongKid?2:1);
    var pssh=Box("pssh",U(0x01000000),Convert.FromHexString("EDEF8BA979D64ACEA3C827DCD51D21ED"),U(1),kid,U(0));
    var tkhd=new byte[16]; tkhd[15]=1;
    var sample=Box("encv",new byte[78],Box("sinf",Box("frma",Encoding.ASCII.GetBytes("avc1")),
        Box("schm",U(0),Encoding.ASCII.GetBytes("cenc"),U(0x10000)),Box("schi",Box("tenc",tenc))));
    return Join(Box("ftyp",Encoding.ASCII.GetBytes("isom"),U(0)),Box("moov",pssh,
        Box("trak",Box("tkhd",tkhd),Box("mdia",Box("hdlr",new byte[8],Encoding.ASCII.GetBytes("vide")),
        Box("minf",Box("stbl",Box("stsd",U(0),U(1),sample)))))));
}
static byte[] BoundFragment(uint track=1,uint size=32,int offsetDelta=0)
{
    var tfhd=Box("tfhd",U(0x20000),U(track));
    var mfhd=Box("mfhd",U(0),U(1));
    var senc=Box("senc",U(0),U(1),new byte[8]);
    var saiz=Box("saiz",U(0),new byte[]{8},U(1));
    var trun=Box("trun",U(0x201),U(1),U(0),U(size));
    var saio=Box("saio",U(0),U(1),U((uint)(8+mfhd.Length+8+tfhd.Length+trun.Length+16)));
    var moof=Box("moof",mfhd,Box("traf",tfhd,trun,senc,saiz,saio));
    trun=Box("trun",U(0x201),U(1),U((uint)(moof.Length+8+offsetDelta)),U(size));
    return Join(Box("moof",mfhd,Box("traf",tfhd,trun,senc,saiz,saio)),Box("mdat",new byte[32]));
}
var binding=DrmInitValidator.BindInitialization(BoundInit(),"cenc",true,false);
if(binding.Tracks.Length!=1 || binding.Tracks[0].TrackId!=1) throw new Exception("Track evidence.");
if(DrmInitValidator.ValidateBoundFragment(BoundFragment(),binding).Samples!=1) throw new Exception("Sample evidence.");
RejectInventory(()=>DrmInitValidator.BindInitialization(BoundInit(true),"cenc",true,false));
RejectInventory(()=>DrmInitValidator.BindInitialization(BoundInit(),"cenc",false,true));
RejectInventory(()=>DrmInitValidator.ValidateBoundFragment(BoundFragment(track:2),binding));
RejectInventory(()=>DrmInitValidator.ValidateBoundFragment(BoundFragment(size:33),binding));
RejectInventory(()=>DrmInitValidator.ValidateBoundFragment(BoundFragment(size:31),binding));
RejectInventory(()=>DrmInitValidator.ValidateBoundFragment(BoundFragment(offsetDelta:-1),binding));
Console.WriteLine("DRM track and sample binding fixtures passed.");

var dashLinks=new List<DrmInventoryValidator.ManifestBinding>();
DrmInventoryValidator.ValidateDash(Encoding.UTF8.GetBytes(mpd),inv,dashLinks);
if(dashLinks.Count!=1 || dashLinks[0].InitId!="init" || dashLinks[0].FragmentId!="seg" || dashLinks[0].KeyId!=null)
    throw new Exception("DASH binding evidence.");
var hlsLinks=new List<DrmInventoryValidator.ManifestBinding>();
DrmInventoryValidator.ValidateHls(Encoding.UTF8.GetBytes(hls),inv,hlsLinks);
if(hlsLinks.Count!=1 || hlsLinks[0].InitId!="init" || hlsLinks[0].FragmentId!="seg" || hlsLinks[0].KeyId!="key")
    throw new Exception("HLS binding evidence.");

var testPackage=new DrmPackage{TenantId=Guid.NewGuid(),AssetId=Guid.NewGuid(),ProviderPackageRef="testpkg",Scheme="cenc",Widevine=true};
var manifestBytes=Encoding.UTF8.GetBytes(mpd.Replace("value=\"cbcs\"","value=\"cenc\""));
var artifacts=new Dictionary<string,byte[]>{{"init",BoundInit()},{"seg",BoundFragment()},{"dash",manifestBytes}};
DrmArtifactInventory MakeInventory(Dictionary<string,byte[]> files)=>new(testPackage.TenantId,testPackage.AssetId,testPackage.ProviderPackageRef,testPackage.Scheme,
    files.Select(x=>new DrmArtifactEntry(x.Key,x.Key=="dash"?"dash":x.Key=="init"?"init":"fragment",Convert.ToHexString(SHA256.HashData(x.Value)),x.Value.Length)).ToArray());
var inventory=MakeInventory(artifacts);
var fake=new FixtureProvider(inventory,artifacts);
var verifier=new DrmStructuralVerifier(fake);
var observed=new List<int>();
var checkedEvidence=await verifier.VerifyAsync(testPackage,DrmInventoryValidator.Digest(inventory),CancellationToken.None,false,
    (done,total)=>{if(total!=3)throw new Exception("Total");observed.Add(done);return Task.CompletedTask;});
if(checkedEvidence.ArtifactCount!=3 || checkedEvidence.ByteCount!=artifacts.Values.Sum(x=>x.Length) ||
    !observed.SequenceEqual(new[]{1,2,3})) throw new Exception("Full verification evidence.");
static async Task RejectGate(Func<Task> action)
{
    try { await action(); } catch(InvalidDataException) { return; }
    throw new Exception("Invalid package passed structural gate.");
}
var digest2=DrmInventoryValidator.Digest(inventory);
fake.Inventory=inventory with {TenantId=Guid.NewGuid()};
await RejectGate(()=>verifier.VerifyAsync(testPackage,digest2,CancellationToken.None));
fake.Inventory=inventory;
fake.Files=new Dictionary<string,byte[]>(artifacts){{"unused",BoundFragment()}};
fake.Inventory=MakeInventory(fake.Files);
await RejectGate(()=>verifier.VerifyAsync(testPackage,DrmInventoryValidator.Digest(fake.Inventory),CancellationToken.None));
fake.Inventory=inventory; fake.Files=new Dictionary<string,byte[]>(artifacts);
fake.Files["seg"]=BoundFragment(track:2);
await RejectGate(()=>verifier.VerifyAsync(testPackage,digest2,CancellationToken.None));
fake.Inventory=MakeInventory(fake.Files);
await RejectGate(()=>verifier.VerifyAsync(testPackage,DrmInventoryValidator.Digest(fake.Inventory),CancellationToken.None));
fake.Files=new Dictionary<string,byte[]>(artifacts); fake.Inventory=inventory;
using(var cancelled=new CancellationTokenSource())
{
    try
    {
        await verifier.VerifyAsync(testPackage,digest2,cancelled.Token,false,(done,total)=>{cancelled.Cancel();return Task.CompletedTask;});
        throw new Exception("Cancellation ignored.");
    }
    catch(OperationCanceledException) when(cancelled.IsCancellationRequested) { }
}
if((await verifier.VerifyAsync(testPackage,digest2,CancellationToken.None)).ArtifactCount!=3)throw new Exception("Slot not released.");
Console.WriteLine("DRM integrated structural gate fixtures passed.");

await AuthorizationFixtures.RunAsync();
LocaleFixtures.Run();
ApiMessageFixtures.Run();
MediaTrackFixtures.Run();
MoneyFixtures.Run();
ChargeFixtures.Run();
RegionFixtures.Run();
AudienceReplayFixtures.Run();
DvrCaptureFixtures.Run();
ReplayReviewFixtures.Run();
DvrAggregateFixtures.Run();
PublisherWindowFixtures.Run();

sealed class FixtureProvider(DrmArtifactInventory inventory,Dictionary<string,byte[]> files):IDrmLicenseProvider
{
    public DrmArtifactInventory Inventory {get;set;}=inventory;
    public Dictionary<string,byte[]> Files {get;set;}=files;
    public Task<DrmArtifactInventory> FetchInventoryAsync(DrmPackage package,string digest,CancellationToken ct)
    {ct.ThrowIfCancellationRequested();return Task.FromResult(Inventory);}
    public Task<byte[]> FetchArtifactAsync(DrmPackage package,string digest,string id,string sha,CancellationToken ct)
    {ct.ThrowIfCancellationRequested();return Task.FromResult(Files[id]);}
    public Task<DrmCleanupReceipt> CleanupAsync(DrmPackagingJob job,CancellationToken ct)=>throw new NotSupportedException();
    public Task<DrmPackagingReceipt> PackageAsync(DrmPackagingJob job,CancellationToken ct)=>throw new NotSupportedException();
    public Task<DrmPackageAttestation> VerifyAsync(DrmPackage package,string sha,CancellationToken ct)=>throw new NotSupportedException();
    public Task<DrmManifestGrant> ManifestAsync(DrmPackage package,DrmLicenseContext context,CancellationToken ct)=>throw new NotSupportedException();
    public Task<byte[]> IssueAsync(DrmPackage package,DrmLicenseContext context,byte[] challenge,CancellationToken ct)=>throw new NotSupportedException();
}
