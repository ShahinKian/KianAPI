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
