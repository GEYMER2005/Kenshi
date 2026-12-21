using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;

internal static class MtmdOwnedMerge
{
    // QA-only: the observed key was registered by ShadowSiblingQa, not the product.
    // Future runtime integration must separately prove its real native owner ID/key.
    internal const string ModId="bridge-audit-shadow-qa";
    internal const string OwnedKey="connected-custody-shadow-v1";
    const int Cap=262144, Portion=131072;
    static readonly UTF8Encoding Utf8=new(false,true);
    internal sealed record Scope(string Mod,string Lineage,string Source,string Destination,object NativeGame,object NativeMap);
    // The host may supply these only after proving both native committed fences
    // and identifying exact bytes in the selected native game. Not credentials.
    internal sealed record Commit(string Lineage,long Revision,string PayloadSha256);
    readonly record struct Entry(string Key,int Start,int Data,int Length,int End);
    internal static byte[]? Merge(Scope expected,Scope observed,Commit old,Commit replacement,
        ReadOnlySpan<byte> original,ReadOnlySpan<byte> candidate)
    {
        if(expected is null||observed is null||old is null||replacement is null||
           expected.Mod!=ModId||observed.Mod!=ModId||!Key(expected.Lineage)||expected.Lineage!=observed.Lineage||
           expected.Lineage!=old.Lineage||expected.Lineage!=replacement.Lineage||
           !ExactPath(expected.Source,observed.Source)||!ExactPath(expected.Destination,observed.Destination)||
           ExactPath(expected.Source,expected.Destination)||
           expected.NativeGame is null||expected.NativeMap is null||
           !ReferenceEquals(expected.NativeGame,observed.NativeGame)||!ReferenceEquals(expected.NativeMap,observed.NativeMap)||
           old.Revision<0||old.Revision==long.MaxValue||replacement.Revision!=old.Revision+1||
           original.Length is <12 or >Cap||candidate.Length is <1 or >Portion||
           !MatchDigest(candidate,replacement.PayloadSha256))return null;
        try{
            if(!original[..4].SequenceEqual("MTMD"u8)||BinaryPrimitives.ReadInt32LittleEndian(original[4..])!=1)return null;
            int count=BinaryPrimitives.ReadInt32LittleEndian(original[8..]);
            if(count is <1 or >64)return null;
            int pos=12;Entry? own=null;
            var keys=new HashSet<string>(StringComparer.Ordinal);
            for(int i=0;i<count;i++){
                int start=pos,n=Read7(original,ref pos);
                if(n is <1 or >256||n>original.Length-pos)return null;
                string key=Utf8.GetString(original.Slice(pos,n));pos+=n;
                if(!Key(key)||!keys.Add(key)||original.Length-pos<4)return null;
                int bytes=BinaryPrimitives.ReadInt32LittleEndian(original[pos..]);pos+=4;
                if(bytes<0||bytes>Portion||bytes>original.Length-pos)return null;
                if(key==OwnedKey)own=new(key,start,pos,bytes,pos+bytes);
                pos+=bytes;
            }
            if(pos!=original.Length||own is not {} e||e.Length==0||
               !MatchDigest(original.Slice(e.Data,e.Length),old.PayloadSha256))return null;
            int size=original.Length-e.Length+candidate.Length;
            if(size>Cap)return null;
            var result=new byte[size];
            original[..(e.Data-4)].CopyTo(result);
            BinaryPrimitives.WriteInt32LittleEndian(result.AsSpan(e.Data-4),candidate.Length);
            candidate.CopyTo(result.AsSpan(e.Data));
            original[e.End..].CopyTo(result.AsSpan(e.Data+candidate.Length));
            return result;
        }catch(ArgumentException){return null;}
    }
    static bool ExactPath(string? a,string? b){
        try {
            return a is not null&&b is not null&&Path.IsPathFullyQualified(a)&&Path.IsPathFullyQualified(b)&&
                a==Path.TrimEndingDirectorySeparator(Path.GetFullPath(a))&&
                b==Path.TrimEndingDirectorySeparator(Path.GetFullPath(b))&&
                string.Equals(a,b,OperatingSystem.IsWindows()?StringComparison.OrdinalIgnoreCase:StringComparison.Ordinal);
        }catch(ArgumentException){return false;}catch(NotSupportedException){return false;}
    }
    static bool Key(string? x)=>x is {Length:>0 and <=256}&&x==x.Trim()&&!x.Any(char.IsControl);
    static bool MatchDigest(ReadOnlySpan<byte> bytes,string? expected)
        => expected is {Length:64}&&string.Equals(Convert.ToHexString(SHA256.HashData(bytes)),expected,StringComparison.Ordinal);
    static int Read7(ReadOnlySpan<byte> src,ref int pos){
        if(pos>=src.Length)return -1;
        int a=src[pos++];
        if((a&128)==0)return a;
        if(pos>=src.Length)return -1;
        int b=src[pos++];
        if(b is <1 or >2)return -1; // canonical 128..256 only
        return (a&127)|(b<<7);
    }
}
