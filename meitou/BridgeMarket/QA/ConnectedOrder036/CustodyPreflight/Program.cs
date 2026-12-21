using System;
using System.IO;
using System.Linq;
using System.Text;
using LivingEconomyBridge.ConnectedOrder;
const string Key="custody-section";
int checks=0;
void Check(bool expected,string name){if(!expected)throw new Exception(name);checks++;}
byte[] Frame(int magic,int version,int count,Action<BinaryWriter> write){
  using var m=new MemoryStream();using(var w=new BinaryWriter(m,Encoding.UTF8,true)){w.Write(magic);w.Write(version);w.Write(count);write(w);}return m.ToArray();
}
byte[] Container(params (string Name,byte[] Bytes)[] entries)=>Frame(0x444D544D,1,entries.Length,w=>{foreach(var (name,bytes) in entries){w.Write(name);w.Write(bytes.Length);w.Write(bytes);}});
void Refuses(byte[] data,string label){
  try{_=CustodyPreflight.Section(data,Key);}
  catch(Exception e)when(e is IOException or InvalidDataException or FormatException or ArgumentException){checks++;return;}
  throw new Exception("accepted "+label);
}
byte[] payload=[1,2,3], fixture=Container(("other",[]),(Key,payload),("tail",[5]));
Check(CustodyPreflight.Section(fixture,Key)!.SequenceEqual(payload),"specific section");
Check(CustodyPreflight.Section(fixture,"absent") is null,"missing section");
Check(CustodyPreflight.Section(fixture,Key.ToUpperInvariant()) is null,"case not ignored");
for(int len=0;len<fixture.Length;len++)Refuses(fixture[..len],"every truncated prefix");
Refuses([..fixture,0],"trailing byte");
Refuses(Container((Key,payload),("other",[1]),("other",[2])),"duplicate outside requested section");
Refuses(Container((Key,payload),(Key,[2])),"duplicate exact section");
Refuses(Container((Key,[])),"empty target");
Refuses(Container(("",[1])),"empty name");
Refuses(Container((new string('x',257),[1])),"overlong name");
Refuses(Container((Key,new byte[131073])),"section size bounds");
Refuses(Container((Key,new byte[131072]),("other",new byte[131072])),"whole container size bound");
Check(CustodyPreflight.Section(Container((Key,new byte[131072])),Key) is {Length:131072},"inclusive section max");
Refuses(Frame(0x444D544D,2,1,_=>{}),"unsupported version");
Refuses(Frame(0x444D544C,1,1,_=>{}),"wrong magic");
foreach(var n in new[]{-1,0,65,int.MaxValue})Refuses(Frame(0x444D544D,1,n,_=>{}),"section count");
Refuses(Frame(0x444D544D,1,1,w=>{w.Write((byte)1);w.Write((byte)0xff);w.Write(0);}),"invalid UTF8");
Refuses(Frame(0x444D544D,1,1,w=>w.Write(new byte[]{0x80,0x80,0x80,0x80,0x80,0x00})),"six-byte 7-bit prefix");
Refuses(Frame(0x444D544D,1,1,w=>{w.Write(Key);w.Write(-1);}),"negative size");
Refuses(Frame(0x444D544D,1,2,w=>{w.Write(Key);w.Write(1);w.Write((byte)5);w.Write("ignored");w.Write(20);}),"oversize ignored section");
var returned=CustodyPreflight.Section(fixture,Key)!;returned[0]=0;
Check(CustodyPreflight.Section(fixture,Key)![0]==1,"returned bytes do not alias input");
var scope=new BusinessCustodyEnvelope.Scope("worktown",11,[new("shop","counter","owner","depot",12)]);
var data=BusinessCustodyEnvelope.Encode(scope,new(1,scope.Lineage,scope.Buyer,7,[]))!;
Check(data is {Length:>0}&&BusinessCustodyEnvelope.Decode(scope,data)?.Revision==7,"domain scope roundtrip");
Check(BusinessCustodyEnvelope.Decode(scope with {Buyer=99},data) is null,"wrong anchor");
Check(BusinessCustodyEnvelope.Decode(scope with {Lineage="other-town"},data) is null,"wrong lineage");
var live=CustodySaveFence.Commit(scope.Lineage,7,data);
var fromSidecar=CustodyPreflight.Section(Container((Key,data)),Key)!;
Check(CustodySaveFence.Match(live,scope.Lineage,7,fromSidecar)==CustodySaveFence.Check.Exact,"native fence exact");
Check(CustodySaveFence.Match(live,scope.Lineage,8,fromSidecar)==CustodySaveFence.Check.InFlightOrMismatch,"wrong revision");
Check(CustodySaveFence.Match(live,scope.Lineage,7,[])==CustodySaveFence.Check.InFlightOrMismatch,"missing journal fenced");
Check(CustodySaveFence.Match(null,scope.Lineage,7,fromSidecar)==CustodySaveFence.Check.InFlightOrMismatch,"sidecar alone no authority");
Check(CustodySaveFence.Match(null,scope.Lineage,7,[])==CustodySaveFence.Check.Missing,"both absent distinct from enrolled");
Check(CustodySaveFence.Match(CustodySaveFence.InFlight(scope.Lineage,7),scope.Lineage,7,data)==CustodySaveFence.Check.InFlightOrMismatch,"hold no authority");
fromSidecar[0]^=1;
Check(CustodySaveFence.Match(live,scope.Lineage,7,fromSidecar)==CustodySaveFence.Check.InFlightOrMismatch,"payload drift");
Console.WriteLine($"M01_STRUCTURAL_PASS checks={checks}");
