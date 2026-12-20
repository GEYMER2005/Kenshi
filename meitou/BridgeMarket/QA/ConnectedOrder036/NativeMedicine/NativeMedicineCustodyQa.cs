using System;
using System.IO;
using System.Linq;
using System.Numerics;
using Meitou.Data.Gameplay.Ai;
using Meitou.Data.World;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Bodies;using Meitou.Simulation.Ai;using Meitou.Simulation.Movement;
using Meitou.Simulation.Carrying;
using Meitou.Simulation.FirstAid;
using Meitou.Simulation.Items;
using Meitou.Simulation.Population;
using LivingEconomyBridge.Meitou;

public sealed class NativeMedicineCustodyQa : IMod
{
 public void Initialize(ModContext ctx){
   var p=Environment.GetEnvironmentVariable("LEB_LIMIT_SAVE");
   if(p is not null&&Path.IsPathFullyQualified(p)&&Path.GetFileName(p)=="Bridge-QA-Limits"&&
      Environment.GetEnvironmentVariable("LEB_LIMIT_MODE")=="native_med_guard"&&ScopedMedicalSelectorQa.Install(ctx))
      ctx.AddSystem("native-medicine-custody-qa",_=>new Check(ctx.Log,p),SystemAnchor.End);
 }
 sealed class Check(Action<string> log,string save):ITickSystem
 {
    const string Tag="leb-native-medical-qa";
    const string Counter="18.35:17-rebirth-INGAME";
    bool done,treat;
    long start;
    CharacterId medic,patient;
    ItemInstance? exactKit, normalKit;
    float charges,beforeWounds,normalCharges;
    void End(bool ok,string s){done=true;ScopedMedicalSelectorQa.Clear();log($"MED_QA_END pass={ok} {s}");}
    bool Fit(World w,CharacterCold c,int i)=>!c.IsPlayer&&c.Medical is {Dead:false,Incapacitated:false}&&c.Race is {IsRobot:false}&&
      c.Inventory is not null&&c.OrderQueue.Count==0&&!c.InCombat&&!c.Fleeing&&!c.IsImprisoned&&
      c.Carrying.IsNone&&c.CarriedBy.IsNone&&!CarrySystem.Asleep(w.Characters,i);
    public void SlowWorld(World w){
      if(done||w.Tick<500||w.Settings.Server is not null||w.Players.Seats.Count!=1||w.Start.SaveFolder!=save||
         w.SystemOf<PopulationSystem>()?.Data is not {} p||w.SystemOf<BodySystem>() is not {} body)return;
      if(exactKit is null){
        var market=w.Squads.All.SingleOrDefault(x=>x.Shop?.Building==Counter);
        if(market is null){if(w.Tick>6200)End(false,"native owner not loaded");return;}
        var kit=w.Squads.All.Where(x=>x.Shop is not null&&x.Faction==market.Faction)
             .SelectMany(x=>x.Shop!.Containers).Distinct()
             .Select(key=>(key,grid:w.Fixtures.Find(key)?.Contents)).Where(x=>x.grid is not null)
             .SelectMany(x=>x.grid!.Items.Select(i=>(x.key,grid:x.grid!,item:i)))
             .Where(x=>x.item.ItemFunction==ItemInfo.FirstAidKitFunction&&x.item.Quantity>0&&x.item.Charges>12&&
               x.item.Contents is null&&!x.item.Unique&&string.IsNullOrEmpty(x.item.Tags))
             .OrderBy(x=>x.key,StringComparer.Ordinal).FirstOrDefault();
        if(kit.item is null){if(w.Tick>6200)End(false,"no genuine organic medical kit in physical stores");return;}
        var actors=w.Squads.All.Where(x=>x.Shop is null&&x.Faction==market.Faction)
          .SelectMany(x=>x.Members).Distinct().Select(id=>(Id:id,pos:w.Characters.TryResolveNext(id,out var i)?i:-1))
          .Where(x=>x.pos>=0&&w.Characters.IsAlive(x.Id)&&w.Characters.Cold(x.pos) is {} c&&Fit(w,c,x.pos))
          .Select(x=>(x.Id,x.pos,c:w.Characters.Cold(x.pos)!,at:w.Characters.Next[x.pos].Position)).ToArray();
        var pair=(from m in actors
                  where m.c.Inventory!.All().All(q=>q.ItemFunction!=ItemInfo.FirstAidKitFunction)
                  from n in actors
                  where m.Id!=n.Id&&m.c.SquadId==n.c.SquadId&&Vector3.Distance(m.at,n.at)<=65&&MathF.Abs(m.at.Y-n.at.Y)<10&&
                        w.ActiveZones?.Contains(WorldLayout.ZoneOf(m.at.X,m.at.Z))==true&&
                        string.Equals(w.Walkability.InteriorNear(m.at,8),w.Walkability.InteriorNear(n.at,8),StringComparison.Ordinal)
                  let parts=n.c.Medical!.Parts
                  let arm=Enumerable.Range(0,parts.Count).FirstOrDefault(i=>!parts[i].IsVital&&parts[i].Flesh>30&&!parts[i].IsDestroyed,-1)
                  where arm>=0
                  orderby Vector3.Distance(m.at,n.at)
                  select (m,n,arm)).FirstOrDefault();
        if(pair.m.c is null){if(w.Tick>6200)End(false,"no awake actual adjacent pair");return;}
        var destination=pair.m.c.Inventory!;
        if(!InventoryTransfer.TryMove(kit.grid,kit.item,destination,1)||
           destination.All().Where(x=>x.ItemFunction==ItemInfo.FirstAidKitFunction).Take(2).ToArray() is not [{ } physical]){
            End(false,"failed to bring existing exact kit into QA actor inventory");return;
        }
        var second=w.Squads.All.Where(x=>x.Shop is not null&&x.Faction==market.Faction)
             .SelectMany(x=>x.Shop!.Containers).Distinct()
             .Select(key=>(key,grid:w.Fixtures.Find(key)?.Contents)).Where(x=>x.grid is not null)
             .SelectMany(x=>x.grid!.Items.Select(i=>(x.key,grid:x.grid!,item:i)))
             .Where(x=>x.item.Record==physical.Record&&x.item.ItemFunction==ItemInfo.FirstAidKitFunction&&
                x.item.Quantity>0&&x.item.Charges>12&&x.item.Contents is null&&!x.item.Unique&&string.IsNullOrEmpty(x.item.Tags))
             .OrderBy(x=>x.key,StringComparer.Ordinal).FirstOrDefault();
        if(second.item is null||!InventoryTransfer.TryMove(second.grid,second.item,destination,1)||
             destination.All().Where(x=>x.ItemFunction==ItemInfo.FirstAidKitFunction).OrderBy(x=>x.Charges).ToArray() is not [{ } preferred,{ } fallback]){
            End(false,"two separate authentic kits unavailable; guarded comparison not proven");return;
        }
        exactKit=preferred;charges=exactKit.Charges;exactKit.SetTag(Tag,"baseline");
        normalKit=fallback;normalCharges=fallback.Charges;
        ScopedMedicalSelectorQa.Track(pair.m.c);
        log($"MED_QA_GUARD trackedHolder=True authenticNormalSource={second.key} markedCharges={charges} normalCharges={normalCharges}");

        medic=pair.m.Id;patient=pair.n.Id;
        var health=pair.n.c.Medical!;
        var ctx=new MedicalContext(body.Constants,body.Options,pair.n.c.Race!);
        health.ApplyHit(pair.arm,new HitDamage(Cut:10f,Blunt:0f,Pierce:0f),ctx);
        beforeWounds=health.Wounds.Sum();
        if(beforeWounds<=0||health.Dead||health.Incapacitated){End(false,"test injury did not create an awake patient's native open wound");return;}
        var cmd=w.GiveOrder(medic,TaskType.FirstAidOrder,target:patient);
        start=w.Tick;
        log($"MED_QA_START actualSource={kit.key} medic={w.LastingIds.GetOrGive(medic).Value} patient={w.LastingIds.GetOrGive(patient).Value} charges={charges} openWounds={beforeWounds} nativeOrder={cmd.Verdict} fixtureOnly=True");
        if(!cmd.CanRun)End(false,"native first aid order refused");
        return;
      }
      if(!w.Characters.TryResolveNext(medic,out var mslot)||!w.Characters.TryResolveNext(patient,out var pslot)||
         w.Characters.Cold(mslot) is not {} mdata||w.Characters.Cold(pslot) is not {Medical:{} current})return;
      treat|=FirstAidSystem.AtTreatment(mdata,(CharacterTask)w.Characters.Next[mslot].Task);
      float open=current.Wounds.Sum();
      if(normalKit is not null&&normalKit.Charges<normalCharges&&treat){
          bool markedIntact=BitConverter.SingleToInt32Bits(exactKit.Charges)==BitConverter.SingleToInt32Bits(charges)&&
             exactKit.Quantity==1&&exactKit.TagOf(Tag)=="baseline"&&mdata.Inventory?.All().Any(x=>ReferenceEquals(x,exactKit))==true;
          End(markedIntact,$"nativeTreatment=True normalUsed=True untagged={normalCharges}->{normalKit.Charges} marked={charges}->{exactKit.Charges} reservedIntact={markedIntact} openWounds={beforeWounds}->{open}");return;
      }
      if(w.Tick-start>2500)End(false,$"guarded completion not witnessed treatment={treat} marked={charges}->{exactKit.Charges} normal={normalCharges}->{normalKit?.Charges} wounds={beforeWounds}->{open}");

    }
 }
}
