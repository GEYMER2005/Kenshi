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
      Environment.GetEnvironmentVariable("LEB_LIMIT_MODE") is ("native_med_distinct_own_one" or "native_med_distinct_cold"))
   {
      bool cold=Environment.GetEnvironmentVariable("LEB_LIMIT_MODE")=="native_med_distinct_cold";
      if(cold||ScopedMedicalSelectorQa.Install(ctx))
         ctx.AddSystem("native-medicine-distinct-qa",_=>new Check(ctx.Log,p,cold),SystemAnchor.End);
   }

 }
 sealed class Check(Action<string> log,string save,bool cold):ITickSystem
 {
    const string Tag="leb-native-medical-qa";
    const string Counter="18.35:17-rebirth-INGAME";
    bool done,treat,warmed;
    long start,stableSince,nextDiagnostic;
    int decrements;
    static bool Genuine(ItemInstance x)=>x.ItemFunction==ItemInfo.FirstAidKitFunction&&x.Quantity==1&&float.IsFinite(x.Charges)&&float.IsFinite(x.MaxCharges)&&x.Charges>12&&x.Charges<=x.MaxCharges&&x.Contents is null&&!x.Unique&&string.IsNullOrEmpty(x.Tags);
    ulong medicId,patientId;
    float previousOrdinary;
    static int Bits(float f)=>BitConverter.SingleToInt32Bits(f);
    static bool Used(ItemInstance i)=>float.IsFinite(i.Charges)&&float.IsFinite(i.MaxCharges)&&i.Charges>0&&i.Charges<i.MaxCharges;
    void CheckCold(World w){
      var raw=Environment.GetEnvironmentVariable("LEB_MED_DISTINCT_MANIFEST")?.Split('|');
      if(raw is not [var m,var p,var record,var b1,var b2]||!ulong.TryParse(m,out var mi)||!ulong.TryParse(p,out var pi)||
         mi==0||pi==0||mi==pi||string.IsNullOrWhiteSpace(record)||!int.TryParse(b1,out var mark)||!int.TryParse(b2,out var ordinary)||mark==ordinary)
      {End(false,"external manifest missing or invalid; no mutation");return;}
      var mid=w.LastingIds.Find(new(mi));var pid=w.LastingIds.Find(new(pi));
      if(!w.Characters.TryResolveNext(mid,out var ms)||!w.Characters.TryResolveNext(pid,out var ps)||
         !w.Characters.IsAlive(mid)||!w.Characters.IsAlive(pid)||
         w.Characters.Cold(ms) is not {IsPlayer:false,Inventory:{} bag} holder||holder.LastingId.Value!=mi||
         w.Characters.Cold(ps) is not {IsPlayer:false,Medical:{} health} person||person.LastingId.Value!=pi){
         if(w.Tick>6200)End(false,"native actors not loaded or exact stable identities do not roundtrip");return;
      }
      var items=bag.All().Where(x=>x.Record==record&&x.ItemFunction==ItemInfo.FirstAidKitFunction).Take(3).ToArray();
      var a=items.Where(x=>x.TagOf(Tag)=="baseline").Take(2).ToArray();
      var b=items.Where(x=>string.IsNullOrEmpty(x.TagOf(Tag))).Take(2).ToArray();
      bool pass=items.Length==2&&a is [var first]&&b is [var second]&&first.Quantity==1&&second.Quantity==1&&
        Used(first)&&Used(second)&&Bits(first.Charges)==mark&&Bits(second.Charges)==ordinary&&health.Wounds.Sum()==0f;
      End(pass,$"coldNativeOnly=True noHydration=True nativeObservedKits={items.Length} exactBits={pass} manifest={string.Join("|",raw)} wounds={health.Wounds.Sum():R}");
    }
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
      if(cold){CheckCold(w);return;}
      if(exactKit is null){
        var market=w.Squads.All.SingleOrDefault(x=>x.Shop?.Building==Counter);
        if(market is null){if(w.Tick>6200)End(false,"native owner not loaded");return;}
        var stocks=w.Squads.All.Where(x=>x.Shop is not null&&x.Faction==market.Faction)
             .SelectMany(x=>x.Shop!.Containers).Distinct(StringComparer.Ordinal)
             .Select(key=>(key,grid:w.Fixtures.Find(key)?.Contents)).Where(x=>x.grid is not null)
             .SelectMany(x=>x.grid!.Items.Select(i=>(x.key,grid:x.grid!,item:i)))
             .Where(x=>Genuine(x.item)).OrderBy(x=>x.key,StringComparer.Ordinal).ToArray();
        var actors=w.Squads.All.Where(x=>x.Shop is null&&x.Faction==market.Faction)
          .SelectMany(x=>x.Members).Distinct().Select(id=>(Id:id,pos:w.Characters.TryResolveNext(id,out var i)?i:-1))
          .Where(x=>x.pos>=0&&w.Characters.IsAlive(x.Id)&&w.Characters.Cold(x.pos) is {} c&&Fit(w,c,x.pos)&&c.Faction==market.Faction)
          .Select(x=>(x.Id,x.pos,c:w.Characters.Cold(x.pos)!,at:w.Characters.Next[x.pos].Position)).ToArray();
        var one=actors.Select(m=>(m,owned:m.c.Inventory!.All().Where(x=>x.ItemFunction==ItemInfo.FirstAidKitFunction).Take(2).ToArray()))
              .Where(x=>x.owned is [var item]&&Genuine(item)).ToArray();
        var matching=one.Select(x=>(x.m,ordinary:x.owned[0],source:stocks.FirstOrDefault(b=>b.item.Record==x.owned[0].Record&&
             b.item.Charges<=x.owned[0].Charges&&!ReferenceEquals(b.grid,x.m.c.Inventory)&&!ReferenceEquals(b.grid,x.m.c.Inventory!.Backpack?.Contents))))
             .Where(x=>x.source.item is not null).ToArray();
        var close=(from x in matching
                   from n in actors
                   let m=x.m
                   where m.Id!=n.Id&&m.c.SquadId==n.c.SquadId&&Vector3.Distance(m.at,n.at)<=65&&MathF.Abs(m.at.Y-n.at.Y)<10&&
                     w.ActiveZones?.Contains(WorldLayout.ZoneOf(m.at.X,m.at.Z))==true&&w.ActiveZones?.Contains(WorldLayout.ZoneOf(n.at.X,n.at.Z))==true
                   select (m,n,x.ordinary,x.source)).ToArray();
        var sameRoom=close.Where(x=>string.Equals(w.Walkability.InteriorNear(x.m.at,8),w.Walkability.InteriorNear(x.n.at,8),StringComparison.Ordinal)).ToArray();
        var pair=(from x in sameRoom
                  let parts=x.n.c.Medical!.Parts
                  let arm=Enumerable.Range(0,parts.Count).FirstOrDefault(i=>!parts[i].IsVital&&parts[i].Flesh>30&&!parts[i].IsDestroyed,-1)
                  where arm>=0
                  orderby Vector3.Distance(x.m.at,x.n.at)
                  select (x.m,x.n,x.ordinary,x.source,arm)).FirstOrDefault();
        if(pair.m.c is null){
           if(w.Tick>=nextDiagnostic){
              nextDiagnostic=w.Tick+300;
              log($"MED_DISTINCT_READY tick={w.Tick} eligibleNonShop={actors.Length} exactlyOneOwnedGenuine={one.Length} physicalSources={stocks.Length} matchingRecordAndPriority={matching.Length} adjacentSameSquad={close.Length} sameNativeRoom={sameRoom.Length} viable=0 fixtureOnly=True");
           }
           if(w.Tick>6200)End(false,"no eligible native same-squad pair with one genuine owned kit and a prioritized matching source");return;
        }
        var kit=pair.source;
        var destination=pair.m.c.Inventory!;
        if(!InventoryTransfer.TryMove(kit.grid,kit.item,destination,1)||
             destination.All().Where(x=>x.ItemFunction==ItemInfo.FirstAidKitFunction).Take(3).ToArray() is not [{},{ }]||
             destination.All().Count(x=>ReferenceEquals(x,pair.ordinary))!=1||
             destination.All().Where(x=>x.ItemFunction==ItemInfo.FirstAidKitFunction&&!ReferenceEquals(x,pair.ordinary)).SingleOrDefault() is not {} moved||
             !Genuine(moved)||moved.Record!=pair.ordinary.Record){
            End(false,"one exact native source moved but the two-kit check failed, discard fixture copy");return;
        }
        exactKit=moved;charges=moved.Charges;
        normalKit=pair.ordinary;normalCharges=normalKit.Charges;previousOrdinary=normalCharges;
        ScopedMedicalSelectorQa.Track(pair.m.c);
        log($"MED_QA_GUARD trackedHolder=True physicalFutureProtectedSource={kit.key} ordinaryAlreadyOwned=True markedCharges={charges} normalCharges={normalCharges}");

        medic=pair.m.Id;patient=pair.n.Id;
        var health=pair.n.c.Medical!;
        var ctx=new MedicalContext(body.Constants,body.Options,pair.n.c.Race!);
        health.ApplyHit(pair.arm,new HitDamage(Cut:20f,Blunt:0f,Pierce:0f),ctx);
        beforeWounds=health.Wounds.Sum();
        if(beforeWounds<=0||health.Dead||health.Incapacitated){End(false,"test injury did not create an awake patient's native open wound");return;}
        var cmd=w.GiveOrder(medic,TaskType.FirstAidOrder,target:patient);
        start=w.Tick;
        medicId=w.LastingIds.GetOrGive(medic).Value;patientId=w.LastingIds.GetOrGive(patient).Value;
        log($"MED_QA_START actualSource={kit.key} medic={medicId} patient={patientId} charges={charges} openWounds={beforeWounds} nativeOrder={cmd.Verdict} fixtureOnly=True");
        if(!cmd.CanRun)End(false,"native first aid order refused");
        return;
      }
      if(!w.Characters.TryResolveNext(medic,out var mslot)||!w.Characters.TryResolveNext(patient,out var pslot)||
         w.Characters.Cold(mslot) is not {} mdata||w.Characters.Cold(pslot) is not {Medical:{} current})return;
      treat|=FirstAidSystem.AtTreatment(mdata,(CharacterTask)w.Characters.Next[mslot].Task);
      float open=current.Wounds.Sum();
      if(!warmed&&normalKit is not null&&normalKit.Charges<normalCharges){End(false,"native selector chose existing ordinary kit before new source; no charged variant inferred");return;}
      if(!warmed&&normalKit is not null&&exactKit.Charges<charges&&treat){
          bool realNativeCache=ScopedMedicalSelectorQa.HasExactCache(mdata,exactKit);
          if(!realNativeCache||normalKit.Charges!=normalCharges||open<=0){
             End(false,$"native active med cache warm precondition absent cache={realNativeCache} wounds={open}");return;
          }
          exactKit.SetTag(Tag,"baseline");
          charges=exactKit.Charges;
          warmed=true;
          log($"MED_QA_CACHE_WARM existingNativeRef=True actualTick={w.Tick} reservedCharge={charges} ordinaryCharge={normalCharges}");
          return;
      }

      if(warmed&&normalKit is {} other){
         bool exactRefs=mdata.Inventory?.All().Any(x=>ReferenceEquals(x,exactKit))==true&&
             mdata.Inventory?.All().Any(x=>ReferenceEquals(x,other))==true;
         bool protectedIntact=Bits(exactKit.Charges)==Bits(charges)&&exactKit.TagOf(Tag)=="baseline";
         if(!exactRefs||!protectedIntact||!string.IsNullOrEmpty(other.TagOf(Tag))||exactKit.Quantity!=1||other.Quantity!=1){
            End(false,"live custody/identity or protected charge changed");return;
         }
         if(other.Charges>previousOrdinary){End(false,"ordinary charge increased unexpectedly");return;}
         if(other.Charges<previousOrdinary){
            if(!treat){End(false,"ordinary charge decreased without witnessed native first aid");return;}
            decrements++;previousOrdinary=other.Charges;stableSince=0;
            log($"MED_DISTINCT_DECREMENT tick={w.Tick} count={decrements} ordinaryBits={Bits(other.Charges)} wounds={open:R}");
         }
         bool treating=FirstAidSystem.AtTreatment(mdata,(CharacterTask)w.Characters.Next[mslot].Task);
         bool settled=open==0f&&!treating;
         if(!settled)stableSince=0;else if(stableSince==0)stableSince=w.Tick;
         bool twoUsed=Used(exactKit)&&Used(other)&&Bits(exactKit.Charges)!=Bits(other.Charges);
         if(settled&&w.Tick-stableSince>=60){
            if(decrements<2||!twoUsed||medicId==0||patientId==0){End(false,$"native wound exhausted before required used distinct charges; decrements={decrements} twoUsedDistinct={twoUsed}");return;}
            done=true;
            log($"MED_QA_END pass=True nativeTwoUsedDistinct=True ordinaryDecrements={decrements} wounds=0 stableTicks={w.Tick-stableSince} manifest={medicId}|{patientId}|{exactKit.Record}|{Bits(exactKit.Charges)}|{Bits(other.Charges)}");
            return;
         }
      }
      if(w.Tick-start>2500)End(false,$"native scene did not reach zero wounds + stable bits; ordinaryDecrements={decrements} wounds={open:R} initialOrdinary={normalCharges:R} ordinaryNow={normalKit?.Charges:R}");

    }
 }
}
