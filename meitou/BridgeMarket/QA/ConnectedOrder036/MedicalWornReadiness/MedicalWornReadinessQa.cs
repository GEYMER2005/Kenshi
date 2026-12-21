using System;
using System.IO;
using System.Linq;
using System.Numerics;
using Meitou.Data.World;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Carrying;
using Meitou.Simulation.Items;
using Meitou.Simulation.Population;

public sealed class MedicalWornReadinessQa:IMod
{
 public void Initialize(ModContext ctx){
   var s=Environment.GetEnvironmentVariable("LEB_LIMIT_SAVE");
   if(s is not null&&Path.IsPathFullyQualified(s)&&Path.GetFileName(s)=="Bridge-QA-MedDistinctOwned"&&
      Environment.GetEnvironmentVariable("LEB_LIMIT_MODE")=="native_med_worn_observe")
      ctx.AddSystem("native-medical-worn-observe",_=>new Probe(s,ctx.Log),SystemAnchor.End);
 }
 sealed class Probe(string save,Action<string> log):ITickSystem
 {
   const ulong Medic=3681820066925510661UL, Patient=3681820066925510662UL;
   const string Record="209-gamedata.base", Tag="leb-native-medical-qa", Source="18.35:17-rebirth-INGAME/6",
     Counter="18.35:17-rebirth-INGAME", Owner="11624-Dialogue (10).mod";
   const int Protected=1124069463,Ordinary=1125160933;
   const string Observe="readOnly=True noHydration=True nativeReturnProof=False";
   long next;
   bool ended;
   static int Bits(ItemInstance i)=>BitConverter.SingleToInt32Bits(i.Charges);
   static bool IsKit(ItemInstance i)=>i.Record==Record&&i.ItemFunction==ItemInfo.FirstAidKitFunction;
   static string Section(Inventory root,ItemInstance item)=>root.Backpack?.Contents is {} worn&&worn.Items.Any(x=>ReferenceEquals(x,item))
      ?"worn-backpack":root.Items.Any(x=>ReferenceEquals(x,item))?"root":"other-or-unverified";
   // Capacity is deliberately not simulated. Native inventory copies can carry
   // live item or nested-grid references; this readiness probe never calls Add.
   const string FitNotTested="unknown-read-only-no-fit";
   public void SlowWorld(World w){
     if(ended||w.Tick<500||w.Tick<next||w.Settings.Server is not null||w.Players.Seats.Count!=1||
        !string.Equals(w.Start.SaveFolder,save,StringComparison.OrdinalIgnoreCase)||
        w.SystemOf<PopulationSystem>()?.Data is not {} p||w.ActiveZones is not {} active)return;
     next=w.Tick+300;
     var host=w.LastingIds.Find(new(Medic));var patient=w.LastingIds.Find(new(Patient));
     if(host.IsNone||patient.IsNone||!w.Characters.TryResolveNext(host,out var slot)||!w.Characters.TryResolveNext(patient,out var pslot)||
        !w.Characters.IsAlive(host)||!w.Characters.IsAlive(patient)||
        w.Characters.Cold(pslot) is not {IsPlayer:false} peer||peer.LastingId.Value!=Patient||
        w.Characters.Cold(slot) is not {IsPlayer:false,Inventory:{} bag} holder||holder.LastingId.Value!=Medic){
       log($"MED_WORN_HOLDER tick={w.Tick} stablePairNotLoaded=True {Observe}");
       if(w.Tick>=6200)ended=true;
       return;
     }
     var vals=bag.All().Where(IsKit).Take(3).ToArray();
     var marks=vals.Where(x=>x.TagOf(Tag)=="baseline"&&Bits(x)==Protected&&x.Quantity==1).Take(2).ToArray();
     var unmarks=vals.Where(x=>string.IsNullOrEmpty(x.TagOf(Tag))&&Bits(x)==Ordinary&&x.Quantity==1).Take(2).ToArray();
     bool exact=vals.Length==2&&marks.Length==1&&unmarks.Length==1;
     var lot=exact?marks[0]:null;
     var wore=bag.Backpack?.Contents;
     log($"MED_WORN_HOLDER tick={w.Tick} holder={Medic} patient={Patient} holderSquad={holder.SquadId} record={Record} distinctExact={exact} taggedBits={(lot is null?"unknown":Bits(lot).ToString())} taggedSection={(lot is null?"unknown":Section(bag,lot))} ordinaryBits={(exact?Bits(unmarks[0]).ToString():"unknown")} ordinarySection={(exact?Section(bag,unmarks[0]):"unknown")} nativeWorn={wore is not null&&!ReferenceEquals(wore,bag)} detachedWornFitsExactTagged={FitNotTested} {Observe}");
     var shops=w.Squads.All.Where(x=>x.Shop?.Building==Counter).Take(2).ToArray();
     if(shops is [var shopSquad]&&shopSquad.Shop is {} shop&&p.FactionId(shopSquad.Faction)==Owner&&
        shop.Containers.Count(k=>k==Source)==1&&w.Fixtures.Find(Source) is {Contents:{} g} f){
        bool activeSource=active.Contains(WorldLayout.ZoneOf(f.Position.X,f.Position.Z));
        bool disjoint=!ReferenceEquals(g,shop.Stock)&&!ReferenceEquals(g,bag)&&!ReferenceEquals(g,wore)&&
           w.Squads.All.Where(x=>x.Shop is not null).SelectMany(x=>x.Shop!.Containers)
           .Count(k=>ReferenceEquals(w.Fixtures.Find(k)?.Contents,g))==1;
        string owner=f.Owner<0?"unknown":(p.FactionId(f.Owner)??"unknown");
        string ownerResult=owner==Owner?"explicit-match":f.Owner<0?"implicit-shop-membership-only":"explicit-mismatch";
        log($"MED_WORN_SOURCE tick={w.Tick} kind=native-shop-fixture key={Source} active={activeSource} sameOwner={ownerResult} fixtureOwner={owner} distinctPhysical={disjoint} sameRecordStacks={g.Items.Count(IsKit)} detachedFitsExactTagged={FitNotTested} warehouseAuthority=False {Observe}");
     }else log($"MED_WORN_SOURCE tick={w.Tick} originUnknown=True key={Source} {Observe}");
     var at=w.Characters.Next[slot].Position;
     var census=(from squad in w.Squads.All
       where squad.Faction==holder.Faction&&squad.Shop is null&&squad.Ai?.Contract is null
       from id in squad.Members
       let pos=w.Characters.TryResolveNext(id,out var i)?i:-1
       where id!=host&&id!=patient&&pos>=0&&w.Characters.IsAlive(id)
       let c=w.Characters.Cold(pos)
       where c is {IsPlayer:false,Medical:{Dead:false,Incapacitated:false},IsImprisoned:false,InCombat:false,Fleeing:false}&&
         c.Faction==holder.Faction&&c.Jobs.Count==0&&c.OrderQueue.Count==0&&c.Carrying.IsNone&&c.CarriedBy.IsNone&&
         !CarrySystem.Asleep(w.Characters,pos)&&c.Age>=0.9f
       let grid=c.Inventory?.Backpack?.Contents
       let place=w.Characters.Next[pos].Position
       let distance=Vector3.Distance(at,place)
       where grid is not null&&!ReferenceEquals(c.Inventory,grid)&&distance<=900&&active.Contains(WorldLayout.ZoneOf(place.X,place.Z))
       orderby c.LastingId.Value==0,distance
       select (id,c,grid,distance)).Take(12).ToArray();
     foreach(var x in census)log($"MED_WORN_CANDIDATE tick={w.Tick} stable={(x.c.LastingId.Value!=0&&w.LastingIds.Find(x.c.LastingId)==x.id?x.c.LastingId.Value:0)} runtime={x.id} squad={x.c.SquadId} distance={x.distance:R} nativeWorn=True detachedFitsExactTagged={FitNotTested} provenance=existingLoadedNpc compatibilityAuthority=False {Observe}");
     log($"MED_WORN_END tick={w.Tick} eligibleEquippedCandidates={census.Length} holderHasWorn={wore is not null} {Observe}");
     if(w.Tick>=1700)ended=true;
   }
 }
}
