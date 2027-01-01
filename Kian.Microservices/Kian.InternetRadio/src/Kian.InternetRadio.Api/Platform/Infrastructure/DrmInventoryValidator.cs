#nullable enable
using System.Security.Cryptography;
using System.Text;
using System.Xml;
using System.Xml.Linq;

namespace Kian.InternetRadio.Api.Platform.Infrastructure;


// Versioned canonical inventory commitment. Explicit, deliberately narrow VOD manifest profiles.
public static class DrmInventoryValidator
{
    public sealed record ManifestBinding(string InitId,string FragmentId,string? KeyId);
    private static bool Id(string? s)=>s is {Length:>0 and <=120} && s.All(c=>char.IsAsciiLetterOrDigit(c) || c is '-' or '_');
    private static bool Hash(string? s)=>s is {Length:64} && s.All(char.IsAsciiHexDigit);
    public static string Digest(DrmArtifactInventory inventory)
    {
        if(inventory.TenantId==Guid.Empty || inventory.AssetId==Guid.Empty ||
            inventory.PackageRef is not {Length:>0 and <=200} ||
            !inventory.PackageRef.All(c=>char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or '.') ||
            inventory.Scheme is not ("cenc" or "cbcs") || inventory.Artifacts is not {Length:>0 and <=4096})
            throw new InvalidDataException("Invalid inventory.");
        var ids=new HashSet<string>(StringComparer.Ordinal);
        long total=0;
        foreach(var entry in inventory.Artifacts)
        {
            if(entry is null || !Id(entry.Id) || !ids.Add(entry.Id) || !Hash(entry.Sha256) ||
                entry.Kind is not ("init" or "fragment" or "dash" or "hls") ||
                entry.Length<=0 || entry.Length>(entry.Kind switch {"init"=>4194304,"fragment"=>16777216,_=>524288}))
                throw new InvalidDataException("Invalid inventory artifact.");
            total+=entry.Length;
            if(total>8L*1024*1024*1024) throw new InvalidDataException("Inventory byte budget exceeded.");
        }
        if(!inventory.Artifacts.Any(x=>string.Equals(x.Kind, "init", StringComparison.Ordinal)) || !inventory.Artifacts.Any(x=>string.Equals(x.Kind, "fragment", StringComparison.Ordinal)) ||
            !inventory.Artifacts.Any(x=>x.Kind is "dash" or "hls")) throw new InvalidDataException("Incomplete inventory.");
        var sb=new StringBuilder("kian-drm-inventory-v1\n");
        sb.Append(inventory.TenantId.ToString("D")).Append('\n').Append(inventory.AssetId.ToString("D")).Append('\n')
            .Append(inventory.PackageRef).Append('\n').Append(inventory.Scheme).Append('\n');
        foreach(var entry in inventory.Artifacts.OrderBy(x=>x.Id,StringComparer.Ordinal))
            sb.Append(entry.Id).Append('|').Append(entry.Kind).Append('|').Append(entry.Sha256.ToUpperInvariant())
                .Append('|').Append(entry.Length.ToString(System.Globalization.CultureInfo.InvariantCulture)).Append('\n');
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(sb.ToString())));
    }
    public static void Check(DrmArtifactInventory inventory,Guid tenant,Guid asset,string packageRef,string scheme,string digest)
    {
        if(inventory.TenantId!=tenant || inventory.AssetId!=asset || !string.Equals(inventory.PackageRef, packageRef, StringComparison.Ordinal) ||
            !string.Equals(inventory.Scheme, scheme, StringComparison.Ordinal) || !Hash(digest) ||
            !CryptographicOperations.FixedTimeEquals(Convert.FromHexString(Digest(inventory)),Convert.FromHexString(digest)))
            throw new InvalidDataException("Inventory commitment mismatch.");
    }
    public static void CheckArtifact(DrmArtifactEntry entry,byte[] bytes)
    {
        if(bytes.Length!=entry.Length || !Hash(entry.Sha256) ||
            !CryptographicOperations.FixedTimeEquals(SHA256.HashData(bytes),Convert.FromHexString(entry.Sha256)))
            throw new InvalidDataException("Artifact commitment mismatch.");
    }
    private static void Reference(Dictionary<string,DrmArtifactEntry> entries,string? id,string kind,HashSet<string> used)
    {
        if(!Id(id) || !entries.TryGetValue(id!,out var entry) || !string.Equals(entry.Kind, kind, StringComparison.Ordinal))
            throw new InvalidDataException("Unknown or incompatible manifest artifact.");
        used.Add(id!);
    }
    public static IReadOnlySet<string> ValidateDash(byte[] bytes,DrmArtifactInventory inventory,ICollection<ManifestBinding>? bindings=null)
    {
        if(bytes.Length is <1 or >524288) throw new InvalidDataException("Manifest size.");
        var entries=inventory.Artifacts.ToDictionary(x=>x.Id,StringComparer.Ordinal);
        var root=ReadDashRoot(bytes);
        XNamespace ns="urn:mpeg:dash:schema:mpd:2011";
        if(root.Name!=ns+"MPD" || !string.Equals((string?)root.Attribute("type"), "static", StringComparison.Ordinal))
            throw new InvalidDataException("Unsupported MPD.");
        ValidateDashElements(root,ns);
        var used=new HashSet<string>(StringComparer.Ordinal);
        var periods=root.Elements(ns+"Period").ToArray();
        if(periods.Length==0 || root.Elements().Count()!=periods.Length) throw new InvalidDataException("Missing period.");
        foreach(var period in periods)
        {
            var sets=period.Elements(ns+"AdaptationSet").ToArray();
            if(sets.Length==0 || period.Elements().Count()!=sets.Length) throw new InvalidDataException("Missing adaptation set.");
            foreach(var set in sets)
            {
                var protection=set.Elements(ns+"ContentProtection").ToArray();
                if(protection.Length!=1 || protection[0].HasElements ||
                    !string.Equals((string?)protection[0].Attribute("schemeIdUri"), "urn:mpeg:dash:mp4protection:2011", StringComparison.Ordinal) ||
                    !string.Equals((string?)protection[0].Attribute("value"), inventory.Scheme, StringComparison.Ordinal))
                    throw new InvalidDataException("Missing protection signaling.");
                var reps=set.Elements(ns+"Representation").ToArray();
                if(reps.Length==0 || set.Elements().Count()!=reps.Length+1) throw new InvalidDataException("Missing representation.");
                foreach(var rep in reps)
                {
                    var lists=rep.Elements(ns+"SegmentList").ToArray();
                    if(lists.Length!=1 || rep.Elements().Count()!=1) throw new InvalidDataException("Unsupported segment addressing.");
                    var list=lists[0]; var inits=list.Elements(ns+"Initialization").ToArray(); var segments=list.Elements(ns+"SegmentURL").ToArray();
                    if(inits.Length!=1 || segments.Length==0 || list.Elements().Count()!=segments.Length+1 ||
                        inits[0].HasElements || segments.Any(x=>x.HasElements)) throw new InvalidDataException("Invalid segment list.");
                    Reference(entries,(string?)inits[0].Attribute("sourceURL"),"init",used);
                    foreach(var segment in segments)
                    {
                        Reference(entries,(string?)segment.Attribute("media"),"fragment",used);
                        bindings?.Add(new ManifestBinding((string)inits[0].Attribute("sourceURL")!, (string)segment.Attribute("media")!,null));
                    }
                }
            }
        }
        return used;
    }
    public static IReadOnlySet<string> ValidateHls(byte[] bytes,DrmArtifactInventory inventory,ICollection<ManifestBinding>? bindings=null)
    {
        if(bytes.Length is <1 or >524288 || !string.Equals(inventory.Scheme, "cbcs", StringComparison.Ordinal)) throw new InvalidDataException("Unsupported HLS.");
        var entries=inventory.Artifacts.ToDictionary(x=>x.Id,StringComparer.Ordinal);
        var lines=ReadHlsLines(bytes);
        var used=new HashSet<string>(StringComparer.Ordinal);
        bool key=false,map=false,pending=false,ended=false; int segments=0;
        string? keyId=null,initId=null;
        foreach(var line in lines.Skip(1))
        {
            if(line.Length==0) continue;
            if(ended) throw new InvalidDataException("Trailing playlist data.");
            if(line.StartsWith("#EXT-X-KEY:",StringComparison.Ordinal))
            {
                keyId=ReadHlsKey(line,pending); key=true;
            }
            else if(line.StartsWith("#EXT-X-MAP:URI=\"",StringComparison.Ordinal) && line.EndsWith('"'))
            {
                initId=ReadHlsMap(line,pending,key,entries,used); map=true;
            }
            else if(line.StartsWith("#EXTINF:",StringComparison.Ordinal))
            {
                ValidateHlsDuration(line,key,map,pending);
                pending=true;
            }
            else if(string.Equals(line, "#EXT-X-ENDLIST", StringComparison.Ordinal))
            {
                if(pending || segments==0) throw new InvalidDataException("Incomplete playlist.");
                ended=true;
            }
            else if(line.StartsWith("#EXT-X-VERSION:",StringComparison.Ordinal) ||
                line.StartsWith("#EXT-X-TARGETDURATION:",StringComparison.Ordinal) ||
                line.StartsWith("#EXT-X-MEDIA-SEQUENCE:",StringComparison.Ordinal))
            {
                ValidateHlsMetadata(line,pending);
            }
            else if(string.Equals(line, "#EXT-X-PLAYLIST-TYPE:VOD", StringComparison.Ordinal) || string.Equals(line, "#EXT-X-INDEPENDENT-SEGMENTS", StringComparison.Ordinal))
            { if(pending) throw new InvalidDataException("Invalid playlist metadata."); }
            else
            {
                AddHlsSegment(line,pending,entries,used,bindings,initId,keyId); pending=false; segments++;
            }
        }
        if(!ended) throw new InvalidDataException("Missing endlist.");
        return used;
    }

    private static string[] ReadHlsLines(byte[] bytes)
    {
        var lines=new UTF8Encoding(false,true).GetString(bytes).Replace("\r\n","\n").Split('\n');
        if(lines.Length>10000 || !string.Equals(lines[0], "#EXTM3U", StringComparison.Ordinal)) throw new InvalidDataException("Invalid playlist.");
        return lines;
    }

    private static XElement ReadDashRoot(byte[] bytes)
    {
        using var stream=new MemoryStream(bytes,false);
        using var reader=XmlReader.Create(stream,new XmlReaderSettings{DtdProcessing=DtdProcessing.Prohibit,XmlResolver=null,
            MaxCharactersInDocument=524288});
        // Bound depth before allocating a tree (LINQ-to-XML traversal assumes bounded nesting).
        while(reader.Read()) if(reader.Depth>12) throw new InvalidDataException("Manifest depth.");
        stream.Position=0;
        using var second=XmlReader.Create(stream,new XmlReaderSettings{DtdProcessing=DtdProcessing.Prohibit,XmlResolver=null,
            MaxCharactersInDocument=524288});
        var root=XDocument.Load(second).Root??throw new InvalidDataException("Empty MPD.");
        return root;
    }

    private static void ValidateDashElements(XElement root,XNamespace ns)
    {
        var allowed=new HashSet<string>(StringComparer.Ordinal){"MPD","Period","AdaptationSet","Representation","ContentProtection","SegmentList","Initialization","SegmentURL"};
        foreach(var element in root.DescendantsAndSelf())
        {
            if(element.Name.Namespace!=ns || !allowed.Contains(element.Name.LocalName) ||
                element.Attributes().Any(x=>!x.IsNamespaceDeclaration && (x.Name.Namespace!=XNamespace.None ||
                    x.Name.LocalName is "href" or "mediaRange" or "range" or "index" or "indexRange")))
                throw new InvalidDataException("Unsupported MPD construct.");
        }
    }

    private static void ValidateHlsMetadata(string line,bool pending)
    {
        if(pending || !uint.TryParse(line[(line.IndexOf(':')+1)..],out _)) throw new InvalidDataException("Invalid playlist metadata.");
    }

    private static string ReadHlsMap(string line,bool pending,bool key,Dictionary<string,DrmArtifactEntry> entries,HashSet<string> used)
    {
        if(pending || !key || line.Length<=16) throw new InvalidDataException("Invalid map.");
        var initId=line[16..^1];
        Reference(entries,initId,"init",used);
        return initId;
    }

    private static void AddHlsSegment(string line,bool pending,Dictionary<string,DrmArtifactEntry> entries,HashSet<string> used,ICollection<ManifestBinding>? bindings,string? initId,string? keyId)
    {
        if(!pending) throw new InvalidDataException("Unsupported playlist construct.");
        Reference(entries,line,"fragment",used);
        bindings?.Add(new ManifestBinding(initId!,line,keyId));
    }

    private static string ReadHlsKey(string line,bool pending)
    {
        // Exact supported profile: FairPlay key URI is a non-network opaque skd identity.
        const string prefix="#EXT-X-KEY:METHOD=SAMPLE-AES,URI=\"skd://";
        const string suffix="\",KEYFORMAT=\"com.apple.streamingkeydelivery\"";
        if(pending || !line.StartsWith(prefix,StringComparison.Ordinal) || !line.EndsWith(suffix,StringComparison.Ordinal) ||
            line.Length<=prefix.Length+suffix.Length || !Id(line[prefix.Length..^suffix.Length]))
            throw new InvalidDataException("Unsupported HLS key.");
        return line[prefix.Length..^suffix.Length];
    }

    private static void ValidateHlsDuration(string line,bool key,bool map,bool pending)
    {
        if(!key || !map || pending || !line.EndsWith(',') ||
            !decimal.TryParse(line[8..^1],System.Globalization.NumberStyles.AllowDecimalPoint,
            System.Globalization.CultureInfo.InvariantCulture,out var duration) || duration<=0)
            throw new InvalidDataException("Invalid segment duration.");
    }
}
