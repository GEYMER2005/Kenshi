using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;

internal static class SyntheticShadowPromotionQa
{
    internal const string Mode="LEB_QA_GUARDED_SHADOW_SPLICE";
    internal const string ExpectedSeed="35747ED1339BDD8D3F4A7A2D8A07801599C706260E9AF3369B7B18C414004DCF";
    static readonly byte[] A="LEB QA A: validated audit input"u8.ToArray();
    static readonly byte[] B="LEB QA B: ordinary replacement"u8.ToArray();
    static readonly byte[] U="LEB QA U: unregistered sibling"u8.ToArray();
    const string Sibling="audit-unrelated-v1";
    const string Lineage="synthetic-shadow-native-qa";
    static string Hash(byte[] bytes)=>Convert.ToHexString(SHA256.HashData(bytes));
    static bool Eq(string? x,string? y)=>x is not null&&y is not null&&
        string.Equals(x,y,OperatingSystem.IsWindows()?StringComparison.OrdinalIgnoreCase:StringComparison.Ordinal);
    static byte[] Envelope(params (string,byte[])[] input){
        using var buffer=new MemoryStream();using var writer=new BinaryWriter(buffer);
        writer.Write("MTMD"u8);writer.Write(1);writer.Write(input.Length);
        foreach(var (name,payload) in input){writer.Write(name);writer.Write(payload.Length);writer.Write(payload);}
        return buffer.ToArray();
    }
    static bool PlainExisting(string file)
    {
        for(string? current=file;current is not null;current=Path.GetDirectoryName(current))
            if((File.GetAttributes(current)&FileAttributes.ReparsePoint)!=0)return false;
        return true;
    }
    internal static byte[]? Prepare(string source,string destination,object game,object map,byte[] native,out string why)
    {
        why="opt-in-disabled";
        if(Environment.GetEnvironmentVariable(Mode)!="1")return null;
        why="scope-not-disposable";
        try{
            var save=Directory.GetParent(source);
            var profile=save?.Parent;
            var run=profile?.Parent;
            var qa=run?.Parent;
            if(qa?.Name!="Kenshi-Dot-QA-Market036-1219"||run?.Name.StartsWith("tz06-m01-",StringComparison.Ordinal)!=true||
               profile?.Name!="profile"||save?.Name!="save"||Path.GetFileName(source)!="shadow-seed"||
               !Eq(save.FullName,Path.GetDirectoryName(destination))||
               !Path.GetFileName(destination).StartsWith("shadow-merge-qa-",StringComparison.Ordinal)||
               Eq(source,destination)||!PlainExisting(source))return null;
            why="target-not-fresh-or-inaccessible";
            // Fail on inaccessible, reparse, directory and normal file alike.
            try{_ = File.GetAttributes(destination);return null;}catch(FileNotFoundException){}
            var input=Path.Combine(source,"meitou-mods",MtmdOwnedMerge.ModId+".dat");
            why="wrong-seed";
            if(!PlainExisting(input))return null;
            byte[] seed=new byte[128];
            using(var f=File.Open(input,FileMode.Open,FileAccess.Read,FileShare.Read)){
                if(f.Length!=seed.Length)return null;f.ReadExactly(seed);
                if(f.ReadByte()!=-1)return null;
            }
            if(Hash(seed)!=ExpectedSeed||(!seed.SequenceEqual(Envelope((MtmdOwnedMerge.OwnedKey,A),(Sibling,U)))&&
               !seed.SequenceEqual(Envelope((Sibling,U),(MtmdOwnedMerge.OwnedKey,A)))))return null;
            why="native-collected-candidate-not-exact";
            if(!native.SequenceEqual(Envelope((MtmdOwnedMerge.OwnedKey,B))))return null;
            why="splice-denied";
            // These are synthetic agreed marker digests, not native custody fences.
            var scope=new MtmdOwnedMerge.Scope(MtmdOwnedMerge.ModId,Lineage,source,destination,game,map);
            var output=MtmdOwnedMerge.Merge(scope,scope,new(Lineage,0,Hash(A)),new(Lineage,1,Hash(B)),seed,B);
            if(output is not null)why="exact-synthetic-qa";
            return output;
        }catch(Exception e)when(e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException){
            why="scope-io-"+e.GetType().Name;return null;
        }
    }
}
