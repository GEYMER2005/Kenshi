using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using LivingEconomyBridge.ConnectedOrder;
using LivingEconomyBridge.Meitou;
using Meitou.Data.Save;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Movement;
using N=LivingEconomyBridge.ConnectedOrder.CityFlowNativeSave052;
using V=LivingEconomyBridge.Meitou.CityFlowV2;
using B=LivingEconomyBridge.ConnectedOrder.BusinessCustodyEnvelope;

int pass=0;
void Check(bool ok,string name){if(!ok)throw new Exception(name);pass++;Console.WriteLine("PASS "+name);}
string Sha(byte[] b)=>Convert.ToHexString(SHA256.HashData(b));
// All test files are new synthetic SDK-produced saves inside the private worktree only.
string scratch=Environment.GetEnvironmentVariable("LEB052_CITYFLOW_SCRATCH")??throw new InvalidOperationException("Set private scratch path.");
const string scratchRoot=@"D:\Kenshi-LEB-Test\DryFcsSiblingWorktree\.d-cli";
if(!Path.IsPathFullyQualified(scratch)||Path.GetDirectoryName(scratch)!=scratchRoot||
    !Path.GetFileName(scratch).StartsWith("CityFlowNativeSave-",StringComparison.Ordinal)||Directory.Exists(scratch)||File.Exists(scratch))
    throw new InvalidOperationException("Private unique SDK scratch only.");
Directory.CreateDirectory(scratch);
string slot=Path.Combine(scratch,N.SlotName),lineage="native-save-audit-test",player="204-gamedata.base",record="sdk-scratch-actor";
ulong stable=0x9328741300000001;
var scope=new B.Scope(lineage,stable,[new("biz","counter","owner","depot",41)]);
var market=new V.Scope(lineage,"scope",4,40,25,["town"],["item"]);
var custodyState=new B.Snapshot(1,lineage,stable,0,[]);
var custodyBody=B.Encode(scope,custodyState)!;
var custodyBytes=JsonSerializer.SerializeToUtf8Bytes(new PreparedCustodyJournal.State(1,lineage,stable,0,Convert.ToBase64String(custodyBody)));
string custodyStamp=CustodySaveFence.Commit(lineage,0,custodyBytes)!;
var cp=new V(market);var clock=new V.Clock(12,14400);
Check(cp.InitializeEmpty(clock,new(lineage,0,0,clock.LogicalSeconds)),"explicit synthetic market genesis");
var seal=cp.Seal()!;
var permit=new N.Permit(slot,new string('A',64),new string('B',64),N.Mode.Cold,lineage,stable,record,0,Sha(custodyBytes),14400,
    new("custody-test","custody-journal"),new("cityflow-test","cityflow-v2"),seal.Checkpoint);
byte[] Mtmd(params (string Name,byte[] Bytes)[] rows)
{
    using var stream=new MemoryStream();using(var writer=new BinaryWriter(stream,Encoding.UTF8,true))
    {writer.Write(0x444D544Du);writer.Write(1);writer.Write(rows.Length);foreach(var row in rows){writer.Write(row.Name);writer.Write(row.Bytes.Length);writer.Write(row.Bytes);}}
    return stream.ToArray();
}
var builder=new SaveBuilder(3);
builder.AddFaction(player,"Synthetic QA",true,1);
var squad=builder.AddPlatoon("TestSquad","Synthetic QA",player,"test-squad",Vector3.Zero);
var actor=builder.AddCharacter(squad,record,"Synthetic QA anchor",player,Vector3.Zero,Quaternion.Identity,true,0,1);
var game=builder.Game;game.Camera.Day=0;game.Camera.Hour=4;game.Camera.Minute=0;
game.LastingIds=SaveLastingIds.Write([new SaveLastingIds.Entry(actor.Handle,stable,record)],0x93287413,1);
actor.Stats!.Strings[N.CustodyStatsKey]=custodyStamp;actor.Stats.Strings[N.MarketStatsKey]=N.ExpectedMarketStamp(permit)!;
game.ModData[permit.CustodyEntry.Mod]=Mtmd((permit.CustodyEntry.System,custodyBytes));game.ModData[permit.MarketEntry.Mod]=Mtmd((permit.MarketEntry.System,seal.Payload));
game.UpdateDerived();game.Write(slot);
var original=N.FingerprintScratch(slot)!;
Check(original is {Files:>=4,Bytes:>0}&&original.Seal.Length==64,"actual SDK SaveBuilder/SaveWriter full tree checksum");
permit=permit with{TreeSeal=original.Seal,QuickSha=original.Quick};
var loaded=SaveGame.Load(slot);
Check(N.InspectDecoded(loaded,original,permit,scope,market).Pass,"actual native SaveGame/lasting-id/player STATS/custody and v2 checkpoint exact");
Check(N.FingerprintScratch(slot)==original,"read-only native save validation does not change bytes");
Check(!N.ExactSlot(slot)&&N.ExactSlot(@"D:\Kenshi-LEB-Test\CityFlowV2Cold052-Run-20261230-010203456\profile\save\Bridge-QA-CityFlowV2")&&
    !N.ExactSlot(@"D:\Kenshi-LEB-Test\CityFlowV2Cold052-Run-20261230-010203456\profile\save\other"),"live scope only direct named D QA slot, scratch not live");
N.Result Inspect(N.Permit? p=null)=>N.InspectDecoded(loaded,original,p??permit,scope,market);
Check(!Inspect(permit with{TreeSeal=new string('C',64)}).Pass&&!Inspect(permit with{QuickSha=new string('C',64)}).Pass,"external whole-tree or quick mismatch");
Check(!Inspect(permit with{Anchor=stable+1}).Pass&&!Inspect(permit with{AnchorRecord="other-record"}).Pass,"wrong durable player anchor/record");
Check(!Inspect(permit with{Lineage="wrong"}).Pass&&!Inspect(permit with{CustodyRevision=1}).Pass,"wrong world lineage or journal revision");
Check(!Inspect(permit with{MarketCheckpoint=seal.Checkpoint with{Revision=seal.Checkpoint.Revision+1}}).Pass,"older self-consistent market payload rejected by expected independent watermark");
Check(!Inspect(permit with{MarketCheckpoint=seal.Checkpoint with{PayloadSha256=new string('C',64)}}).Pass,"exact external payload hash mismatch");
Check(!Inspect(permit with{NativeLogicalSeconds=14401,MarketCheckpoint=seal.Checkpoint with{LogicalSeconds=14401}}).Pass,"no second-precision save rounding guess");
var exactActor=loaded.Platoons.Single().Characters.Single();
var oldStats=exactActor.Stats!.Strings[N.MarketStatsKey];exactActor.Stats.Strings[N.MarketStatsKey]="hold|cityflow-v2";
Check(!Inspect().Pass,"in-flight native STATS fails closed");exactActor.Stats.Strings[N.MarketStatsKey]=oldStats;
exactActor.Stats.Strings.Remove(N.MarketStatsKey);Check(!Inspect().Pass,"missing native STATS cannot regenerate");exactActor.Stats.Strings[N.MarketStatsKey]=oldStats;
var goodMarket=loaded.ModData[permit.MarketEntry.Mod];loaded.ModData.Remove(permit.MarketEntry.Mod);
Check(!Inspect().Pass,"missing mod sidecar cannot regenerate");
loaded.ModData[permit.MarketEntry.Mod]=Mtmd((permit.MarketEntry.System,seal.Payload[..^1]));Check(!Inspect().Pass,"corrupt payload refused");
loaded.ModData[permit.MarketEntry.Mod]=Mtmd((permit.MarketEntry.System,seal.Payload),(permit.MarketEntry.System,seal.Payload));Check(!Inspect().Pass,"duplicate native MTMD entry refused");
loaded.ModData[permit.MarketEntry.Mod]=goodMarket.Concat(new byte[]{1}).ToArray();Check(!Inspect().Pass,"trailing native MTMD bytes refused");
loaded.ModData[permit.MarketEntry.Mod]=goodMarket;
var originalCustody=loaded.ModData[permit.CustodyEntry.Mod];loaded.ModData.Remove(permit.CustodyEntry.Mod);Check(!Inspect().Pass,"existing native custody authority mandatory");
loaded.ModData[permit.CustodyEntry.Mod]=originalCustody;
exactActor.Stats.Strings[N.CustodyStatsKey]="hold|native-save-audit-test|1";Check(!Inspect().Pass,"existing native custody hold fails closed");exactActor.Stats.Strings[N.CustodyStatsKey]=custodyStamp;
var oldIds=loaded.LastingIds!;loaded.LastingIds=SaveLastingIds.Write([new SaveLastingIds.Entry(exactActor.Handle,stable,record),new SaveLastingIds.Entry(exactActor.Handle,stable,record)],0x93287413,1);
Check(!Inspect().Pass,"native duplicate lasting-id row not silently accepted");loaded.LastingIds=oldIds;
loaded.Camera.Minute=1;Check(!Inspect().Pass,"native CAMERA minute clock differs");loaded.Camera.Minute=0;
var virgin=permit with{Mode=N.Mode.ExplicitVirginCandidate,MarketCheckpoint=null};
Check(!Inspect(virgin).Pass,"explicit virgin permit does not overwrite existing data");
loaded.ModData.Remove(permit.MarketEntry.Mod);exactActor.Stats.Strings.Remove(N.MarketStatsKey);
Check(Inspect(virgin) is {Pass:true,VirginCandidate:true,Writes:false}&&!Inspect().Pass,"both physically absent, separately explicit virgin prequalification only; old cold still refuses");
exactActor.Stats.Ints[N.MarketStatsKey]=0;Check(!Inspect(virgin).Pass,"wrong native STATS value type is not virgin absence");exactActor.Stats.Ints.Remove(N.MarketStatsKey);
loaded.ModData[permit.MarketEntry.Mod]=goodMarket;exactActor.Stats.Strings[N.MarketStatsKey]=oldStats;
var callbackOk=new N(permit,scope,market);((IModSaveData)callbackOk).Read(new MemoryStream(seal.Payload));
Check(callbackOk.InspectDecodedReadOnly(loaded,original).Pass,"actual IModSaveData.Read callback exactly matches native save entry");
Check(!new N(permit,scope,market).InspectDecodedReadOnly(loaded,original).Pass,"missing native callback does not silently hydrate from file");
var staleRead=new N(permit,scope,market);((IModSaveData)staleRead).Read(new MemoryStream(seal.Payload[..^1]));
Check(!staleRead.InspectDecodedReadOnly(loaded,original).Pass,"partial or stale native Read bytes refused independently from valid disk");
((IModSaveData)callbackOk).Read(new MemoryStream(seal.Payload));
Check(!callbackOk.InspectDecodedReadOnly(loaded,original).Pass,"duplicate native Read invocation invalidates receipt");
// Native SaveWriter exposes a test-only pre-install fault; actual transaction boundary rolls back old whole slot.
loaded.Camera.Minute=2;bool fault=false;
try{loaded.Write(slot,()=>throw new IOException("scratch before install"));}catch(IOException){fault=true;}
Check(fault&&N.FingerprintScratch(slot)==original,"actual SDK SaveWriter failed-install restores entire original named tree");
Check(SaveGame.Load(slot).Camera.Minute==0,"native old save intact after install rollback");
File.WriteAllText(Path.Combine(slot,"extra-test.txt"),"synthetic extra");
Check(N.FingerprintScratch(slot) is {} altered&&altered.Seal!=original.Seal,"whole tree detects unexpected additional file");
var adapter=new N(permit,scope,market);IModSaveData data=adapter;
data.Read(new MemoryStream(seal.Payload));using var sink=new MemoryStream();bool denied=false;
try{data.Write(sink);}catch(InvalidOperationException){denied=true;}
Check(denied&&sink.Length==0,"actual IModSaveData adapter never writes or replaces a saved sidecar");
using var w=new World(new WorldSettings(),new OpenGroundWalkability((_,_)=>0),[]);
var fence=new FencedBusinessTransactions(slot,scope);
Check(!adapter.BindCold(w,fence).Pass&&!adapter.BindCold(w,fence).Pass,"unloaded scratch World and repeated binding fail closed");
Console.WriteLine($"PASS {pass} actual native SDK scratch save and read-only lifecycle checks; no game, real save, enrollment or market writes.");
