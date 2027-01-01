#nullable enable
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace Kian.InternetRadio.Api.Platform.Infrastructure;

// Conservative initialization segment profile, not proof of encrypted media samples.
public static class DrmInitValidator
{
    public sealed record Evidence(string Scheme,int ProtectedEntries,int PsshCount);
    private readonly record struct Box(string Type,int Start,int End,int Origin);
    private static uint U32(ReadOnlySpan<byte> b)=>BinaryPrimitives.ReadUInt32BigEndian(b);
    private static List<Box> Boxes(ReadOnlySpan<byte> data,int start,int end,ref int budget)
    {
        var result=new List<Box>();
        while(start<end)
        {
            if(--budget<0 || end-start<8) throw new InvalidDataException("Invalid box header or budget.");
            ulong size=U32(data.Slice(start,4)); int header=8;
            var type=Encoding.ASCII.GetString(data.Slice(start+4,4));
            if(size==1)
            {
                if(end-start<16) throw new InvalidDataException("Truncated extended size.");
                size=BinaryPrimitives.ReadUInt64BigEndian(data.Slice(start+8,8)); header=16;
            }
            if(size<(ulong)header || size>(ulong)(end-start)) throw new InvalidDataException("Invalid box size.");
            var next=start+(int)size;
            result.Add(new Box(type,start+header,next,start)); start=next;
        }
        return result;
    }
    private static Box One(List<Box> boxes,string type)
    {
        Box? match=null;
        foreach(var box in boxes.Where(box=>string.Equals(box.Type, type, StringComparison.Ordinal)))
        {
            if(match.HasValue) throw new InvalidDataException("Duplicate required box.");
            match=box;
        }
        return match??throw new InvalidDataException("Missing required box.");
    }
    private static List<Box> Children(ReadOnlySpan<byte> data,Box box,ref int budget)=>Boxes(data,box.Start,box.End,ref budget);
    private static bool NonZero(ReadOnlySpan<byte> bytes)
    {
        foreach(var value in bytes) if(value!=0) return true;
        return false;
    }
    private static void Pssh(ReadOnlySpan<byte> b)
    {
        if(b.Length<24 || b[0]>1 || b[1]!=0 || b[2]!=0 || b[3]!=0 || !NonZero(b.Slice(4,16)))
            throw new InvalidDataException("Invalid PSSH.");
        int offset=20;
        if(b[0]==1)
        {
            if(b.Length<28) throw new InvalidDataException("Truncated PSSH.");
            var count=U32(b.Slice(offset,4)); offset+=4;
            if(count>256 || count>(uint)((b.Length-offset-4)/16)) throw new InvalidDataException("Invalid PSSH KID count.");
            for(int i=0;i<(int)count;i++,offset+=16)
                if(!NonZero(b.Slice(offset,16))) throw new InvalidDataException("Zero PSSH KID.");
        }
        if(b.Length-offset<4 || U32(b.Slice(offset,4))!=(uint)(b.Length-offset-4))
            throw new InvalidDataException("Invalid PSSH payload size.");
    }
    private static void Tenc(ReadOnlySpan<byte> b,string scheme)
    {
        if(b.Length<24 || b[0]>1 || b[1]!=0 || b[2]!=0 || b[3]!=0 || b[4]!=0 ||
            b[6]!=1 || !NonZero(b.Slice(8,16)))
            throw new InvalidDataException("Invalid protected track defaults.");
        if((b[0]==0 && b[5]!=0) || (string.Equals(scheme, "cenc", StringComparison.Ordinal) && b[5]!=0))
            throw new InvalidDataException("Unexpected encryption pattern.");
        if(string.Equals(scheme, "cbcs", StringComparison.Ordinal) && (b[0]!=1 || (b[5]>>4)==0))
            throw new InvalidDataException("Unsupported CBCS pattern.");
        var iv=b[7];
        if(iv==0)
        {
            if(!string.Equals(scheme, "cbcs", StringComparison.Ordinal) || b.Length!=41 || b[24]!=16) throw new InvalidDataException("Invalid constant IV.");
        }
        else if((string.Equals(scheme, "cbcs", StringComparison.Ordinal)?iv!=16:iv is not (8 or 16)) || b.Length!=24)
            throw new InvalidDataException("Invalid per-sample IV.");
    }
    public static Evidence Validate(ReadOnlySpan<byte> data,string scheme)
    {
        if(data.Length is <8 or >4194304 || scheme is not ("cenc" or "cbcs"))
            throw new InvalidDataException("Unsupported initialization segment.");
        int budget=4096,entries=0,pssh=0;
        var top=Boxes(data,0,data.Length,ref budget);
        One(top,"ftyp");
        var moov=Children(data,One(top,"moov"),ref budget);
        foreach(var box in top.Where(box=>string.Equals(box.Type, "pssh", StringComparison.Ordinal))) { Pssh(data[box.Start..box.End]); pssh++; }
        foreach(var box in moov)
        {
            if(string.Equals(box.Type, "pssh", StringComparison.Ordinal)) { Pssh(data[box.Start..box.End]); pssh++; }
            if(!string.Equals(box.Type, "trak", StringComparison.Ordinal)) continue;
            entries+=ValidateTrack(data,box,scheme,ref budget);
        }
        if(entries==0) throw new InvalidDataException("No protected audio/video entries.");
        return new Evidence(scheme,entries,pssh);
    }

    private static int ValidateTrack(ReadOnlySpan<byte> data,Box box,string scheme,ref int budget)
    {
        var entries=0;
        var mdia=Children(data,One(Children(data,box,ref budget),"mdia"),ref budget);
        var hdlr=One(mdia,"hdlr");
        if(hdlr.End-hdlr.Start<12) throw new InvalidDataException("Invalid handler.");
        var handler=Encoding.ASCII.GetString(data.Slice(hdlr.Start+8,4));
        if(handler is not ("vide" or "soun")) return 0;
        var minf=Children(data,One(mdia,"minf"),ref budget);
        var stbl=Children(data,One(minf,"stbl"),ref budget);
        var stsd=One(stbl,"stsd");
        if(stsd.End-stsd.Start<8 || U32(data.Slice(stsd.Start,4))!=0)
            throw new InvalidDataException("Invalid sample description.");
        var samples=Boxes(data,stsd.Start+8,stsd.End,ref budget);
        if(samples.Count==0 || U32(data.Slice(stsd.Start+4,4))!=(uint)samples.Count)
            throw new InvalidDataException("Invalid sample entry count.");
        foreach(var sample in samples)
        {
            int fixedSize=string.Equals(handler, "vide", StringComparison.Ordinal)?78:28;
            if(!string.Equals(sample.Type, (string.Equals(handler, "vide", StringComparison.Ordinal)?"encv":"enca"), StringComparison.Ordinal) || sample.End-sample.Start<fixedSize)
                throw new InvalidDataException("Clear or unsupported sample entry.");
            if(string.Equals(handler, "soun", StringComparison.Ordinal) && (data[sample.Start+8]!=0 || data[sample.Start+9]!=0))
                throw new InvalidDataException("Unsupported audio sample entry version.");
            var children=Boxes(data,sample.Start+fixedSize,sample.End,ref budget);
            var sinf=Children(data,One(children,"sinf"),ref budget);
            var frma=One(sinf,"frma");
            if(frma.End-frma.Start!=4) throw new InvalidDataException("Invalid original format.");
            var schm=One(sinf,"schm");
            if(schm.End-schm.Start!=12 || U32(data.Slice(schm.Start,4))!=0 ||
                !string.Equals(Encoding.ASCII.GetString(data.Slice(schm.Start+4,4)), scheme, StringComparison.Ordinal))
                throw new InvalidDataException("Scheme mismatch.");
            var tenc=One(Children(data,One(sinf,"schi"),ref budget),"tenc");
            Tenc(data[tenc.Start..tenc.End],scheme); entries++;
        }
        return entries;
    }

    public sealed record FragmentEvidence(int Tracks,int Samples);
    public static FragmentEvidence ValidateFragment(ReadOnlySpan<byte> data,int ivSize)
    {
        if(data.Length is <8 or >16777216 || ivSize is not (8 or 16))
            throw new InvalidDataException("Unsupported fragment profile.");
        int budget=4096,tracks=0,total=0;
        var top=Boxes(data,0,data.Length,ref budget);
        var moof=One(top,"moof"); var mdat=One(top,"mdat");
        if(mdat.Start<moof.End || mdat.End==mdat.Start) throw new InvalidDataException("Invalid media payload.");
        var children=Children(data,moof,ref budget);
        var mfhd=One(children,"mfhd");
        if(mfhd.End-mfhd.Start!=8 || U32(data.Slice(mfhd.Start,4))!=0)
            throw new InvalidDataException("Invalid fragment header.");
        var trackIds=new HashSet<uint>();
        foreach(var traf in children)
        {
            if(!string.Equals(traf.Type, "traf", StringComparison.Ordinal)) continue;
            var boxes=Children(data,traf,ref budget);
            var tfhd=One(boxes,"tfhd");
            if(tfhd.End-tfhd.Start<8 || data[tfhd.Start]!=0)
                throw new InvalidDataException("Invalid track fragment header.");
            var trackId=U32(data.Slice(tfhd.Start+4,4));
            if(trackId==0 || !trackIds.Add(trackId)) throw new InvalidDataException("Invalid track identity.");
            var samples=CountFragmentSamples(data,boxes);
            if(samples==0 || total+samples>100000) throw new InvalidDataException("Missing or excessive samples.");
            var senc=One(boxes,"senc");
            var sizes=ReadEncryptionSizes(data[senc.Start..senc.End],samples,ivSize);
            ValidateAuxiliary(data,boxes,tfhd,moof,senc,samples,sizes);
            tracks++; total+=samples;
        }
        if(tracks==0) throw new InvalidDataException("Missing track fragments.");
        return new FragmentEvidence(tracks,total);
    }

    public sealed record TrackBinding(uint TrackId,string Kid,int IvSize);
    public sealed record BoundInitialization(string Scheme,TrackBinding[] Tracks,string[] PsshSystems);
    public static BoundInitialization BindInitialization(ReadOnlySpan<byte> data,string scheme,
        bool widevine,bool playReady)
    {
        Validate(data,scheme);
        int budget=4096;
        var top=Boxes(data,0,data.Length,ref budget);
        var moov=Children(data,One(top,"moov"),ref budget);
        var tracks=new List<TrackBinding>();
        var ids=new HashSet<uint>();
        var systems=new HashSet<string>(StringComparer.Ordinal);
        var declared=new Dictionary<string,HashSet<string>>(StringComparer.Ordinal);
        ReadSystemBindings(data,top,moov,systems,declared);
        ReadTrackBindings(data,moov,tracks,ids,ref budget);
        foreach(var system in new[]{widevine?"EDEF8BA979D64ACEA3C827DCD51D21ED":null,
            playReady?"9A04F07998404286AB92E65BE0885F95":null})
        {
            if(system is null) continue;
            if(!declared.TryGetValue(system,out var kids) || tracks.Any(t=>!kids.Contains(t.Kid)))
                throw new InvalidDataException("Required system version-one PSSH does not cover track KIDs.");
        }
        return new BoundInitialization(scheme,tracks.ToArray(),systems.OrderBy(x=>x,StringComparer.Ordinal).ToArray());
    }
    public static FragmentEvidence ValidateBoundFragment(ReadOnlySpan<byte> data,BoundInitialization init)
    {
        if(init.Tracks.Length==0 || init.Tracks.Select(x=>x.IvSize).Distinct().Count()!=1)
            throw new InvalidDataException("Binding requires a common explicit IV size.");
        var evidence=ValidateFragment(data,init.Tracks[0].IvSize);
        int budget=4096;
        var top=Boxes(data,0,data.Length,ref budget);
        var moof=One(top,"moof"); var mdat=One(top,"mdat");
        var ranges=new List<(long Start,long End)>();
        foreach(var traf in Children(data,moof,ref budget))
        {
            if(!string.Equals(traf.Type, "traf", StringComparison.Ordinal)) continue;
            var boxes=Children(data,traf,ref budget);
            var tfhd=One(boxes,"tfhd");
            var id=U32(data.Slice(tfhd.Start+4,4));
            if(!init.Tracks.Any(t=>t.TrackId==id)) throw new InvalidDataException("Unknown protected track.");
            uint tfFlags=U32(data.Slice(tfhd.Start,4))&0xffffff;
            if((tfFlags&2)!=0 && U32(data.Slice(tfhd.Start+8,4))!=1)
                throw new InvalidDataException("Unexpected sample description.");
            var sampleSizes=ReadSampleRanges(data,boxes,moof,mdat,ranges);
            var senc=One(boxes,"senc");
            var enc=data[senc.Start..senc.End];
            ValidateSubsampleCoverage(enc,sampleSizes,init.Tracks[0].IvSize);
        }
        long next=mdat.Start;
        foreach(var range in ranges.OrderBy(x=>x.Start))
        {
            if(range.Start!=next) throw new InvalidDataException("Overlapping samples or unaccounted media bytes.");
            next=range.End;
        }
        if(next!=mdat.End) throw new InvalidDataException("Incomplete media coverage.");
        return evidence;
    }

    private static int CountFragmentSamples(ReadOnlySpan<byte> data,List<Box> boxes)
    {
        int samples=0;
        foreach(var trun in boxes)
        {
            if(trun.Type is "sgpd" or "sbgp" or "uuid")
                throw new InvalidDataException("Unsupported encryption override.");
            if(!string.Equals(trun.Type, "trun", StringComparison.Ordinal)) continue;
            if(trun.End-trun.Start<8 || data[trun.Start]>1)
                throw new InvalidDataException("Invalid sample run.");
            var flags=U32(data.Slice(trun.Start,4))&0xffffff;
            if((flags&~0xf05u)!=0) throw new InvalidDataException("Unsupported sample run flags.");
            var count=U32(data.Slice(trun.Start+4,4));
            if(count==0 || count>100000 || samples+count>100000)
                throw new InvalidDataException("Invalid sample count.");
            int fields=0;
            foreach(uint flag in new uint[]{0x100,0x200,0x400,0x800}) if((flags&flag)!=0) fields++;
            long expected=8+((flags&1)!=0?4:0)+((flags&4)!=0?4:0)+4L*fields*count;
            if(expected!=trun.End-trun.Start) throw new InvalidDataException("Invalid sample run size.");
            samples+=(int)count;
        }
        return samples;
    }

    private static int[] ReadEncryptionSizes(ReadOnlySpan<byte> enc,int samples,int ivSize)
    {
        if(enc.Length<8 || enc[0]!=0 || U32(enc[..4]) is not (0 or 2) ||
            U32(enc.Slice(4,4))!=(uint)samples) throw new InvalidDataException("Invalid sample encryption header.");
        bool subsamples=enc[3]==2;
        var sizes=new int[samples]; int offset=8;
        for(int i=0;i<samples;i++)
        {
            int start=offset;
            if(enc.Length-offset<ivSize) throw new InvalidDataException("Truncated sample IV.");
            offset+=ivSize;
            if(subsamples)
            {
                if(enc.Length-offset<2) throw new InvalidDataException("Truncated subsample count.");
                int count=BinaryPrimitives.ReadUInt16BigEndian(enc.Slice(offset,2)); offset+=2;
                if(count==0 || count>4096 || count>(enc.Length-offset)/6)
                    throw new InvalidDataException("Invalid subsample count.");
                bool encrypted=false;
                for(int j=0;j<count;j++,offset+=6)
                    encrypted|=U32(enc.Slice(offset+2,4))!=0;
                if(!encrypted) throw new InvalidDataException("Clear subsample signaling.");
            }
            sizes[i]=offset-start;
        }
        if(offset!=enc.Length) throw new InvalidDataException("Unexpected encryption payload.");
        return sizes;
    }

    private static void ReadSystemBindings(ReadOnlySpan<byte> data,List<Box> top,List<Box> moov,HashSet<string> systems,Dictionary<string,HashSet<string>> declared)
    {
        foreach(var box in top.Concat(moov))
        {
            if(!string.Equals(box.Type, "pssh", StringComparison.Ordinal)) continue;
            var payload=data[box.Start..box.End];
            Pssh(payload);
            var system=Convert.ToHexString(payload.Slice(4,16));
            systems.Add(system);
            if(payload[0]!=1) continue;
            if(!declared.TryGetValue(system,out var kids)) declared[system]=kids=new HashSet<string>(StringComparer.Ordinal);
            var count=U32(payload.Slice(20,4));
            for(int i=0;i<(int)count;i++) kids.Add(Convert.ToHexString(payload.Slice(24+i*16,16)));
        }
    }

    private static void ReadTrackBindings(ReadOnlySpan<byte> data,List<Box> moov,List<TrackBinding> tracks,HashSet<uint> ids,ref int budget)
    {
        foreach(var trak in moov)
        {
            if(!string.Equals(trak.Type, "trak", StringComparison.Ordinal)) continue;
            var children=Children(data,trak,ref budget);
            var tkhd=One(children,"tkhd");
            var header=data[tkhd.Start..tkhd.End];
            if(header.Length<16 || header[0]>1) throw new InvalidDataException("Invalid track header.");
            int idOffset=header[0]==0?12:20;
            if(header.Length<idOffset+4) throw new InvalidDataException("Truncated track identity.");
            var id=U32(header.Slice(idOffset,4));
            if(id==0 || !ids.Add(id)) throw new InvalidDataException("Duplicate or zero track identity.");
            var mdia=Children(data,One(children,"mdia"),ref budget);
            var hdlr=One(mdia,"hdlr");
            var handler=Encoding.ASCII.GetString(data.Slice(hdlr.Start+8,4));
            if(handler is not ("vide" or "soun")) continue;
            var minf=Children(data,One(mdia,"minf"),ref budget);
            var stbl=Children(data,One(minf,"stbl"),ref budget);
            var stsd=One(stbl,"stsd");
            var entries=Boxes(data,stsd.Start+8,stsd.End,ref budget);
            if(entries.Count!=1) throw new InvalidDataException("Binding requires one sample description per track.");
            var entry=entries[0];
            var sinf=Children(data,One(Boxes(data,entry.Start+(string.Equals(handler, "vide", StringComparison.Ordinal)?78:28),entry.End,ref budget),"sinf"),ref budget);
            var tenc=One(Children(data,One(sinf,"schi"),ref budget),"tenc");
            var t=data[tenc.Start..tenc.End];
            if(t[7] is not (8 or 16)) throw new InvalidDataException("Binding requires explicit per-sample IV.");
            tracks.Add(new TrackBinding(id,Convert.ToHexString(t.Slice(8,16)),t[7]));
        }
    }

    private static List<uint> ReadSampleRanges(ReadOnlySpan<byte> data,List<Box> boxes,Box moof,Box mdat,List<(long Start,long End)> ranges)
    {
        var sampleSizes=new List<uint>();
        foreach(var trun in boxes)
        {
            if(!string.Equals(trun.Type, "trun", StringComparison.Ordinal)) continue;
            var run=data[trun.Start..trun.End];
            uint flags=U32(run[..4])&0xffffff;
            if((flags&0x201)!=0x201) throw new InvalidDataException("Binding requires explicit run offset and sample sizes.");
            int count=(int)U32(run.Slice(4,4));
            long pos=(long)moof.Origin+BinaryPrimitives.ReadInt32BigEndian(run.Slice(8,4));
            int cursor=12+((flags&4)!=0?4:0);
            for(int i=0;i<count;i++)
            {
                if((flags&0x100)!=0) cursor+=4;
                uint size=U32(run.Slice(cursor,4)); cursor+=4;
                if((flags&0x400)!=0) cursor+=4;
                if((flags&0x800)!=0) cursor+=4;
                if(size==0 || pos<mdat.Start || pos+size>mdat.End)
                    throw new InvalidDataException("Sample outside media payload.");
                ranges.Add((pos,pos+size)); sampleSizes.Add(size); pos+=size;
            }
        }
        return sampleSizes;
    }

    private static void ValidateAuxiliary(ReadOnlySpan<byte> data,List<Box> boxes,Box tfhd,Box moof,Box senc,int samples,int[] sizes)
    {
        // Strict profile: both auxiliary boxes are mandatory; one offset into inline senc.
        var saiz=One(boxes,"saiz"); var z=data[saiz.Start..saiz.End];
        if(z.Length<9 || U32(z[..4])!=0 || U32(z.Slice(5,4))!=(uint)samples ||
            z.Length!=(z[4]==0?9+samples:9)) throw new InvalidDataException("Invalid auxiliary sizes.");
        for(int i=0;i<samples;i++)
            if(sizes[i]!=(z[4]==0?z[9+i]:z[4])) throw new InvalidDataException("Auxiliary size mismatch.");
        var saio=One(boxes,"saio"); var o=data[saio.Start..saio.End];
        if(o.Length<8 || o[0]>1 || (U32(o[..4])&0xffffff)!=0 || U32(o.Slice(4,4))!=1 ||
            o.Length!=(o[0]==0?12:16)) throw new InvalidDataException("Invalid auxiliary offset.");
        // Require default-base-is-moof and no explicit base-data-offset.
        var tfFlags=U32(data.Slice(tfhd.Start,4))&0xffffff;
        if((tfFlags&0x20000)==0 || (tfFlags&1)!=0 || (tfFlags&~0x2003au)!=0)
            throw new InvalidDataException("Unsupported fragment base.");
        int tfSize=8;
        foreach(uint flag in new uint[]{2,8,16,32}) if((tfFlags&flag)!=0) tfSize+=4;
        if(tfhd.End-tfhd.Start!=tfSize) throw new InvalidDataException("Invalid track header size.");
        int moofStart=moof.Origin;
        ulong aux=o[0]==0?U32(o.Slice(8,4)):BinaryPrimitives.ReadUInt64BigEndian(o.Slice(8,8));
        if(aux!=(ulong)(senc.Start+8-moofStart)) throw new InvalidDataException("Auxiliary offset mismatch.");
    }

    private static void ValidateSubsampleCoverage(ReadOnlySpan<byte> enc,List<uint> sampleSizes,int ivSize)
    {
        if(enc[3]==2)
        {
            int offset=8;
            foreach(var size in sampleSizes)
            {
                offset+=ivSize;
                int count=BinaryPrimitives.ReadUInt16BigEndian(enc.Slice(offset,2)); offset+=2;
                ulong bytes=0;
                for(int i=0;i<count;i++,offset+=6)
                    bytes+=(ulong)BinaryPrimitives.ReadUInt16BigEndian(enc.Slice(offset,2))+U32(enc.Slice(offset+2,4));
                if(bytes!=size) throw new InvalidDataException("Subsample coverage mismatch.");
            }
        }
    }
}
