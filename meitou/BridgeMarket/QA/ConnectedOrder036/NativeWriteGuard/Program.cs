using System.Text;
using LivingEconomyBridge.ConnectedOrder;
using Meitou.Simulation;
using J=LivingEconomyBridge.ConnectedOrder.PreparedCustodyJournal;

var path=Path.GetFullPath("isolated-fixture");
J.State Initial(long rev)=>new(1,"scope",7,rev,"observed");
World WorldFixture(){var w=new World();w.Start.SaveFolder=path;return w;}
J Journal()=>new(path,"scope",7,s=>s.Payload=="observed");
(J,World,byte[]) Ready(){
 var w=WorldFixture();var j=Journal();
 Assert(j.TryEnrollVirgin(w,Initial(0),true),"valid virgin");
 return(j,w,Save(j));
}
byte[] Save(J j){using var s=new MemoryStream();j.Write(s);return s.ToArray();}
void Read(J j,byte[] b){using var s=new MemoryStream(b);j.Read(s);}
int n=0;
void Assert(bool ok,string s){if(!ok)throw new Exception(s);n++;}
var data=Ready();
{
 var (j,w,pre)=Ready();int effects=0;
 w.SaveFields.OnSet=v=>!v.StartsWith("hold|",StringComparison.Ordinal);
 Assert(!j.TryApply(w,0,Initial(1),()=>{effects++;return J.ApplyResult.Committed;}),"silent hold return");
 Assert(effects==0&&j.Current==J.Phase.Frozen&&pre.SequenceEqual(Save(j)),"silent hold blocks native callback/cache");
}
{
 var (j,w,pre)=Ready();int effects=0;
 w.SaveFields.OnSet=v=>!v.StartsWith("committed|scope|1|",StringComparison.Ordinal);
 Assert(!j.TryApply(w,0,Initial(1),()=>{effects++;return J.ApplyResult.Committed;}),"silent commit return");
 Assert(effects==1&&j.Current==J.Phase.Frozen&&pre.SequenceEqual(Save(j))&&w.SaveFields.Native=="hold|scope|1","silent commit retains old body/native HOLD");
 var cold=Journal();Read(cold,pre);
 Assert(!cold.TryBind(w)&&cold.Current==J.Phase.Frozen,"cold HOLD rejects old receipt");
}
{
 var (j,w,pre)=Ready();int effects=0;
 w.SaveFields.OnSet=v=>{if(v.StartsWith("hold|",StringComparison.Ordinal))Read(j,pre);return true;};
 Assert(!j.TryApply(w,0,Initial(1),()=>{effects++;return J.ApplyResult.Committed;}),"load while hold setter");
 Assert(effects==0&&j.Current==J.Phase.Frozen&&pre.SequenceEqual(Save(j)),"reentrant load kept old body");
}
{
 var (j,w,pre)=Ready();int effects=0;
 Assert(!j.TryApply(w,0,Initial(1),()=>{effects++;Read(j,pre);return J.ApplyResult.Committed;}),"load while native callback");
 Assert(effects==1&&j.Current==J.Phase.Frozen&&pre.SequenceEqual(Save(j))&&w.SaveFields.Native=="hold|scope|1","reentrant native action stays quarantined");
}
{
 var (j,w,pre)=Ready();
 w.SaveFields.OnSet=v=>{if(v.StartsWith("committed|scope|1|",StringComparison.Ordinal))Read(j,pre);return true;};
 Assert(!j.TryApply(w,0,Initial(1),()=>J.ApplyResult.Committed),"load while commit");
 Assert(j.Current==J.Phase.Frozen&&pre.SequenceEqual(Save(j)),"reentrant commit never publishes new cache");
 var cold=Journal();Read(cold,pre);Assert(!cold.TryBind(w),"new native marker + old body refused");
}
{
 var (j,w,pre)=Ready();int effects=0;
 w.SaveFields.OnGet=v=>v?.StartsWith("hold|",StringComparison.Ordinal)==true?"wrong hold":v;
 Assert(!j.TryApply(w,0,Initial(1),()=>{effects++;return J.ApplyResult.Committed;})&&effects==0,"incorrect hold readback");
}
{
 var (j,w,pre)=Ready();w.SaveFields.OnSet=v=>{if(v.StartsWith("hold|",StringComparison.Ordinal))throw new IOException();return true;};
 Assert(!j.TryApply(w,0,Initial(1),()=>throw new Exception("callback must be unreachable"))&&j.Current==J.Phase.Frozen&&pre.SequenceEqual(Save(j)),"thrown hold setter freezes");
}
{
 var (j,w,pre)=Ready();int writes=w.SaveFields.SetCalls;
 Assert(j.TryBind(w)&&w.SaveFields.SetCalls==writes+1,"preserves compatible bind registration");
 Assert(j.TryApply(w,0,Initial(1),()=>J.ApplyResult.Committed),"successful mutation commits");
 var receipt=Save(j);Assert(!pre.SequenceEqual(receipt),"normal cache published");
 var cold=Journal();Read(cold,receipt);Assert(cold.BoundSnapshot(w)?.Revision==1,"positive cold exact bind");
 Assert(!cold.TryApply(w,0,Initial(1),()=>throw new Exception("stale callback must not execute")),"stale revision refused");
}
{
 var w=WorldFixture();var j=Journal();
 Assert(!j.TryEnrollVirgin(w,Initial(0),false),"no automatic virgin enrollment");
 w.SaveFields.OnSet=_=>false;
 Assert(!j.TryEnrollVirgin(w,Initial(0),true)&&j.Current==J.Phase.Frozen,"silent virgin marker failure");
 try{_=Save(j);throw new Exception("silent virgin wrote a body");}catch(InvalidDataException){n++;}
}
{
 var (j,w,pre)=Ready();
 w.SaveFields.OnGet=v=>{Read(j,pre);return v;};
 Assert(!j.TryBind(w)&&j.Current==J.Phase.Frozen&&pre.SequenceEqual(Save(j)),"readback reentrant load does not reset bind");
}
Console.WriteLine($"M01_WRITE_PASS checks={n}");
