using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace Kian.InternetRadio.Api.Platform.Infrastructure;

// Conservative initialization segment profile, not proof of encrypted media samples.
public static class DrmInitValidator
{
    public sealed record Evidence(string Scheme,int ProtectedEntries,int PsshCount);
    private readonly record struct Box(string Type,int Start,int End);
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
            result.Add(new Box(type,start+header,next)); start=next;
        }
        return result;
    }
    private static Box One(List<Box> boxes,string type)
    {
        Box? match=null;
        foreach(var box in boxes)
            if(box.Type==type)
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
        if(b.Length<24) throw new InvalidDataException("Truncated KID.");
        if((b[0]==0 && b[5]!=0) || (scheme=="cenc" && b[5]!=0))
            throw new InvalidDataException("Unexpected encryption pattern.");
        if(scheme=="cbcs" && (b[0]!=1 || (b[5]>>4)==0))
            throw new InvalidDataException("Unsupported CBCS pattern.");
        var iv=b[7];
        if(iv==0)
        {
            if(scheme!="cbcs" || b.Length!=41 || b[24]!=16) throw new InvalidDataException("Invalid constant IV.");
        }
        else if((scheme=="cbcs"?iv!=16:iv is not (8 or 16)) || b.Length!=24)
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
        foreach(var box in top) if(box.Type=="pssh") { Pssh(data[box.Start..box.End]); pssh++; }
        foreach(var box in moov)
        {
            if(box.Type=="pssh") { Pssh(data[box.Start..box.End]); pssh++; }
            if(box.Type!="trak") continue;
            var mdia=Children(data,One(Children(data,box,ref budget),"mdia"),ref budget);
            var hdlr=One(mdia,"hdlr");
            if(hdlr.End-hdlr.Start<12) throw new InvalidDataException("Invalid handler.");
            var handler=Encoding.ASCII.GetString(data.Slice(hdlr.Start+8,4));
            if(handler is not ("vide" or "soun")) continue;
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
                int fixedSize=handler=="vide"?78:28;
                if(sample.Type!=(handler=="vide"?"encv":"enca") || sample.End-sample.Start<fixedSize)
                    throw new InvalidDataException("Clear or unsupported sample entry.");
                if(handler=="soun" && (data[sample.Start+8]!=0 || data[sample.Start+9]!=0))
                    throw new InvalidDataException("Unsupported audio sample entry version.");
                var children=Boxes(data,sample.Start+fixedSize,sample.End,ref budget);
                var sinf=Children(data,One(children,"sinf"),ref budget);
                var frma=One(sinf,"frma");
                if(frma.End-frma.Start!=4) throw new InvalidDataException("Invalid original format.");
                var schm=One(sinf,"schm");
                if(schm.End-schm.Start!=12 || U32(data.Slice(schm.Start,4))!=0 ||
                    Encoding.ASCII.GetString(data.Slice(schm.Start+4,4))!=scheme)
                    throw new InvalidDataException("Scheme mismatch.");
                var tenc=One(Children(data,One(sinf,"schi"),ref budget),"tenc");
                Tenc(data[tenc.Start..tenc.End],scheme); entries++;
            }
        }
        if(entries==0) throw new InvalidDataException("No protected audio/video entries.");
        return new Evidence(scheme,entries,pssh);
    }
}
