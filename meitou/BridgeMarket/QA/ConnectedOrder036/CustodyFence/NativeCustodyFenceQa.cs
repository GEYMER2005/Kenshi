using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using LivingEconomyBridge.ConnectedOrder;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Saving;
public sealed class NativeCustodyFenceQa : IMod {
 public void Initialize(ModContext ctx){
   var p=Environment.GetEnvironmentVariable("LEB_LIMIT_SAVE");
   var m=Environment.GetEnvironmentVariable("LEB_LIMIT_MODE");
   if(p is not null&&Path.IsPathFullyQualified(p)&&Path.GetFileName(p)=="Bridge-QA-Limits"&&m is ("fence_seed" or "fence_good" or "fence_fail" or "fence_check"))
      ctx.AddSystem("native-custody-fence-test",_=>new Check(ctx.Log,p,m),SystemAnchor.End);
 }
 sealed class Check(Action<string> log,string save,string mode):ITickSystem,IModSaveData {
   const string Key="leb-qa-custody-epoch",Lineage="QA-isolated-fence-v1";
   sealed record Journal(int Schema,string Lineage,ulong Stable,long Revision,long Cash,int PhysicalSlots);
   byte[] bytes=[];
   Journal? old;
   bool invalidRead,controlledThrow,done;
   public void Read(Stream input){
      try{
        using var buffer=new MemoryStream();
        byte[] chunk=new byte[4096];
        int n;
        while((n=input.Read(chunk,0,chunk.Length))>0){
            if(buffer.Length+n>CustodySaveFence.Limit){invalidRead=true;return;}
            buffer.Write(chunk,0,n);
        }
        bytes=buffer.ToArray();
        old=JsonSerializer.Deserialize<Journal>(bytes);
        invalidRead=old is not {Schema:1,Lineage:Lineage,Stable:>0,Revision:1,Cash:>=0,PhysicalSlots:>=0};
      }catch(JsonException){invalidRead=true;}
   }
   public void Write(Stream to){
      if(controlledThrow)throw new IOException("Controlled QA failure after native in-flight custody stamp; no item or money mutation");
      if(bytes.Length==0)throw new InvalidDataException("QA ledger not enrolled");
      to.Write(bytes);
   }
   void End(bool ok,string s){done=true;log($"CUSTODY_FENCE_END pass={ok} {s}");}
   public void SlowWorld(World w){
     if(done||w.Tick<150||w.Settings.Server is not null||w.Players.Seats.Count!=1||w.Start.SaveFolder!=save)return;
     var anchor=w.Players.Seats[0].Selection.FirstOrDefault();
     if(!w.Characters.TryResolveNext(anchor,out var slot)||w.Characters.Cold(slot) is not {IsPlayer:true,Inventory:{} bag})return;
     var stamp=w.SaveFields.String(anchor,CharacterSaveRecord.Stats,Key);
     if(mode=="fence_seed"){
        if(stamp is not null||old is not null||invalidRead){End(false,"fixture is not deliberately fresh isolated enrollment");return;}
        ulong stable=w.LastingIds.GetOrGive(anchor).Value;
        old=new Journal(1,Lineage,stable,1,w.Player.Money,bag.Items.Count);
        bytes=JsonSerializer.SerializeToUtf8Bytes(old);
        if(stable==0||CustodySaveFence.Commit(Lineage,1,bytes) is not {} newStamp){End(false,"invalid QA stamp");return;}
        w.SaveFields.SetString(anchor,CharacterSaveRecord.Stats,Key,newStamp);
        End(w.SaveFields.String(anchor,CharacterSaveRecord.Stats,Key)==newStamp,$"seedRevision=1 nativeAnchor={stable} exactCash={old.Cash} noPhysicalWrites=True");return;
     }
     if(invalidRead||old is not {} baseline||w.LastingIds.Find(new(baseline.Stable))!=anchor||
       w.Player.Money!=baseline.Cash||bag.Items.Count!=baseline.PhysicalSlots){
       End(false,"exact saved baseline or native stable anchor not witnessed");return;
     }
     var checkedState=CustodySaveFence.Match(stamp,Lineage,baseline.Revision,bytes);
     if(mode=="fence_good"){
        End(checkedState==CustodySaveFence.Check.Exact,$"freshProcess=True nativeFence={checkedState} priorSidecarRevision={baseline.Revision} unchangedPhysical=True");return;
     }
     if(mode=="fence_fail"){
        if(checkedState!=CustodySaveFence.Check.Exact){End(false,"controlled write failure needs verified baseline");return;}
        var hold=CustodySaveFence.InFlight(Lineage,baseline.Revision+1)!;
        w.SaveFields.SetString(anchor,CharacterSaveRecord.Stats,Key,hold);
        controlledThrow=true;
        End(w.SaveFields.String(anchor,CharacterSaveRecord.Stats,Key)==hold,$"staleWriteArmed=True safeNativeQuarantine=True priorSidecarRevision={baseline.Revision} unchangedPhysical=True");return;
     }
     bool held=stamp==CustodySaveFence.InFlight(Lineage,2);
     End(held&&checkedState==CustodySaveFence.Check.InFlightOrMismatch,
       $"freshProcess=True originalSidecarRevision={baseline.Revision} nativeQuarantineRevision2={held} staleRejected={checkedState==CustodySaveFence.Check.InFlightOrMismatch} noGoodsOrPurseMutation=True");
   }
 }
}
