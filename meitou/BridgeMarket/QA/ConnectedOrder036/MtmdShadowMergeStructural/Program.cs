using System.Security.Cryptography;
using static MtmdOwnedMerge;
static byte[] M(params (string,byte[])[] records){
 using var ms=new MemoryStream();using var w=new BinaryWriter(ms);
 w.Write("MTMD"u8);w.Write(1);w.Write(records.Length);
 foreach(var (name,bytes) in records){w.Write(name);w.Write(bytes.Length);w.Write(bytes);}
 return ms.ToArray();
}
static string Hash(byte[] bytes)=>Convert.ToHexString(SHA256.HashData(bytes));
var A="old"u8.ToArray();var B="new candidate"u8.ToArray();var before=new byte[]{0,0xFF,1,7};var after=new byte[]{0x80,0xFF,2};
var current=M(("unrelated-π",before),(OwnedKey,A),("tail",after));
var scope=new Scope(ModId,"lineage",Path.GetFullPath("origin"),Path.GetFullPath("dest"),new(),new());
var old=new Commit("lineage",5,Hash(A));var next=new Commit("lineage",6,Hash(B));
int n=0;
void P(bool ok,string name){if(!ok)throw new Exception(name);n++;Console.WriteLine("PASS "+name);}
byte[]? Run(byte[] bytes,Scope? live=null,Commit? prior=null,Commit? incoming=null,byte[]? proposed=null)
 =>Merge(scope,live??scope,prior??old,incoming??next,bytes,proposed??B);
var srcHash=Hash(current);
P(Run(current) is {} output&&output.SequenceEqual(M(("unrelated-π",before),(OwnedKey,B),("tail",after))),"exact opaque siblings before and after remain byte-identical");
P(Hash(current)==srcHash,"source unchanged");
P(Run(M((OwnedKey,A),("empty-sibling",[]))) is not null,"preserve empty unknown sibling");
P(Run([0,..current.Skip(1)]) is null,"wrong magic");
var badVersion=(byte[])current.Clone();badVersion[4]=2;
P(Run(badVersion) is null,"wrong version");
P(Run(M((OwnedKey,A),(OwnedKey,A))) is null,"duplicate own");
P(Run(M((OwnedKey,A),("opaque",before),("opaque",after))) is null,"duplicate sibling");
P(Run([..current,0]) is null,"trailing bytes");
P(Run(current[..^1]) is null,"truncated bytes");
P(Run(M(("unrelated",before))) is null,"owned section absent");
P(Run(M((OwnedKey,A),("large",new byte[131073]))) is null,"oversized sibling");
P(Run(current,proposed:new byte[131073]) is null,"oversized candidate");
P(Run(current,live:scope with{Mod="bridge-connected-order-036"}) is null,"product namespace must not borrow QA key");
P(Run(current,live:scope with{Destination=Path.GetFullPath("wrong")}) is null,"wrong destination");
P(Run(current,live:scope with{Source=Path.GetFullPath("wrong")}) is null,"wrong source");
P(Run(current,live:scope with{Source=scope.Destination,Destination=scope.Source}) is null,"swapped input/final roles");
var sameSlot=scope with{Destination=scope.Source};
P(Merge(sameSlot,sameSlot,old,next,current,B) is null,"same-slot is outside named Save As QA scope");
P(Run(current,live:scope with{NativeGame=new()}) is null,"wrong native game");
P(Run(current,live:scope with{NativeMap=new()}) is null,"wrong native map");
P(Run(current,incoming:next with{Lineage="foreign"}) is null,"wrong lineage");
P(Run(current,incoming:next with{Revision=5}) is null,"wrong revision");
P(Run(current,prior:old with{PayloadSha256=Hash(B)}) is null,"old committed bytes mismatch");
P(Run(current,proposed:A) is null,"candidate committed bytes mismatch");
if(args.Length>0){
 if(args.Length!=2)throw new ArgumentException("Supply exactly the two disposable synthetic QA marker files.");
 var origPath=Path.GetFullPath(args[0]);var rawPath=Path.GetFullPath(args[1]);
 if(Path.GetFileName(origPath)!="bridge-audit-shadow-qa.dat"||Path.GetFileName(rawPath)!="bridge-audit-shadow-qa.dat")
     throw new ArgumentException("Not the disposable shadow QA marker.");
 var initial=File.ReadAllBytes(origPath);var native=File.ReadAllBytes(rawPath);
 var a="LEB QA A: validated audit input"u8.ToArray();
 var b="LEB QA B: ordinary replacement"u8.ToArray();
 var u="LEB QA U: unregistered sibling"u8.ToArray();const string sibling="audit-unrelated-v1";
 bool first=initial.SequenceEqual(M((OwnedKey,a),(sibling,u)));
 bool last=initial.SequenceEqual(M((sibling,u),(OwnedKey,a)));
 P(first||last,"native disposable QA seed has both exact synthetic markers");
 P(native.SequenceEqual(M((OwnedKey,b))),"actual native output lost only unknown marker in this container");
 var o=new Commit(scope.Lineage,23,Hash(a));var q=new Commit(scope.Lineage,24,Hash(b));
 var got=Merge(scope,scope,o,q,initial,b);
 var want=first?M((OwnedKey,b),(sibling,u)):M((sibling,u),(OwnedKey,b));
 P(got is not null&&got.SequenceEqual(want),"memory transform of actual QA input keeps byte-exact unknown sibling in order");
 P(initial.SequenceEqual(File.ReadAllBytes(origPath))&&native.SequenceEqual(File.ReadAllBytes(rawPath)),"both native files unchanged by structural fixture test");
}
Console.WriteLine($"MTMD_OWNED_MERGE_END cases={n} structuralOnly=True durable=False");
