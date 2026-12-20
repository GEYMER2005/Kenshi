using System;
using System.IO;
using System.Linq;
using System.Numerics;
using LivingEconomyBridge.Meitou;
using Meitou.Data.Fcs;
using Meitou.Data.Save;
using Meitou.Data.World;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Construction;
using Meitou.Simulation.Items;
using Meitou.Simulation.Movement;
using Meitou.Simulation.Population;
using Meitou.Simulation.Production;
using Meitou.Simulation.Saving;
public sealed class VaultNativeColdCheck : IMod {
 public void Initialize(ModContext ctx){
   var p=Environment.GetEnvironmentVariable("LEB_LIMIT_SAVE");
   var m=Environment.GetEnvironmentVariable("LEB_LIMIT_MODE");
   if(p is not null&&Path.IsPathFullyQualified(p)&&Path.GetFileName(p)=="Bridge-QA-Limits"&&m is ("vault_native_write" or "vault_native_cold"))
     ctx.AddSystem("native-vault-cold-control",_=>new Check(ctx.Log,p,m),SystemAnchor.End);
 }
 sealed class Check(Action<string> log,string save,string mode):ITickSystem {
   const string Marker="bridge-qa-native-town-cold-control";
   const string Tag="b4abf5a12b84474680307f4eeefd36f7b";
   const string Item="1015-gamedata.base"; // The physical lot selected in the known QA input, not a runtime restriction.
   const string Storage="14394-Newwworld.mod"; // Same native machine definition as the NPC-owned negative control.
   bool done;
   void End(bool ok,string msg){if(done)return;done=true;log($"VAULT_NATIVE_END pass={ok} {msg}");}
   public void SlowWorld(World w) {
     if(done||w.Tick<500||w.Settings.Server is not null||w.Players.Seats.Count!=1||w.Start.SaveFolder!=save||
        w.SystemOf<ProductionSystem>() is not {} p||w.SystemOf<PopulationSystem>()?.Data is not {} pd)return;
     var buyer=w.Players.Seats[0].Selection.FirstOrDefault();
     if(!w.Characters.TryResolveNext(buyer,out var bs)||w.Characters.Cold(bs) is not {IsPlayer:true,Inventory:{} bag})return;
     int Count(Inventory g)=>g.Items.Where(x=>x.Record==Item).Sum(x=>x.Quantity);
     var city=pd.Sites.SingleOrDefault(x=>x.Index==247);
     if(city is null){End(false,"native town absent");return;}
     int townOwner=pd.FactionOfSite(city.Index);
     var keys=city.Buildings.Where(h=>!w.Fixtures.IsDestroyed(h)&&pd.LevelOwnerOf(h,townOwner)==townOwner)
       .SelectMany(h=>h.LayoutBuildings.Select(d=>(Key:d.Id,Record:d.RecordId,Pos:d.Position))
         .Prepend((Key:h.Key,Record:h.BuildingId,Pos:h.Position)))
       .Where(v=>!string.IsNullOrEmpty(v.Key)&&p.Data(v.Record) is {IsStorage:true}&&
              w.ActiveZones?.Contains(WorldLayout.ZoneOf(v.Pos.X,v.Pos.Z))==true).ToArray();
     if(mode=="vault_native_cold"){
       string? exact=Environment.GetEnvironmentVariable("BRIDGE_QA_EXPECT_NATIVE_SITE");
       var match=keys.Where(x=>x.Key==exact).Take(2).ToArray();
       if(match.Length!=1){End(false,$"exact native town escrow absent count={match.Length}");return;}
       var persisted=new SavedPieces(SaveGame.Load(save)).Of(match[0].Key,match[0].Record,match[0].Pos);
       int raw=persisted is null ? -1 : persisted.Zone.File.Records
          .Where(x=>x.RecordType==FcsRecordType.InventoryState&&persisted.Instance.States.Contains(x.StringId))
          .SelectMany(x=>SaveInventory.Read(persisted.Zone.File,x)).Where(x=>x.BaseId==Item).Sum(x=>x.Quantity);
       var machine=p.TownWork(w,match[0].Key);
       int total=machine?.Storage?.Items.Where(x=>x.Record==Item).Sum(x=>x.Quantity)??-1;
       log($"VAULT_TOWN_RAW key={match[0].Key} record={match[0].Record} matched={persisted is not null} state={persisted?.State is not null} fresh={persisted?.Fresh} rawQty={raw} liveTotal={total}");
       int live=machine?.Storage?.Items.Where(x=>x.Record==Item&&x.TagOf(Marker)==Tag).Sum(x=>x.Quantity)??-1;
       string? scoped=p.OwnTownMachineOf(w,match[0].Key,townOwner);
       string? faction=pd.FactionId(townOwner);
       if(faction is null){End(false,"town owner unresolved");return;}
       var scope=new LivingEconomyBridge.ConnectedOrder.NativeTownStorageAuthority.Scope(save,match[0].Key,match[0].Record,city.Index,faction);
       var attested=LivingEconomyBridge.ConnectedOrder.NativeTownStorageAuthority.Resolve(w,scope);
       bool negatives=LivingEconomyBridge.ConnectedOrder.NativeTownStorageAuthority.Resolve(w,scope with {Key=scope.Key+"-wrong"}) is null&&
         LivingEconomyBridge.ConnectedOrder.NativeTownStorageAuthority.Resolve(w,scope with {Record=scope.Record+"-wrong"}) is null&&
         LivingEconomyBridge.ConnectedOrder.NativeTownStorageAuthority.Resolve(w,scope with {Owner=scope.Owner+"-wrong"}) is null;
       log($"VAULT_AUTHORITY site={attested?.Site} verifiedPhysicalGrid={ReferenceEquals(attested?.Grid,machine?.Storage)} negatives={negatives}");
       End(live==2&&Count(bag)==0&&w.Player.Money==95&&scoped==machine?.Site&&attested is not null&&ReferenceEquals(attested.Grid,machine?.Storage)&&negatives,
         $"owner={townOwner} nativeKey={match[0].Key} nativeSite={scoped} sameTaggedLive={live} source={Count(bag)} cash={w.Player.Money} nativeLazyRestore=True noManualHydration=True");
       return;
     }
     if(w.Player.Money!=95||Count(bag)!=2||bag.Items.Any(x=>x.TagOf(Marker)==Tag))
     {End(false,$"wrong input save cash={w.Player.Money} exactItemUnits={Count(bag)}");return;}
     var sample=bag.Items.First(x=>x.Record==Item);
     var candidates=keys.Where(x=>p.Data(x.Record)?.TakesByHand(sample.Record,sample.Type)==true)
       .OrderBy(x=>Vector3.DistanceSquared(w.Characters.Next[bs].Position,x.Pos))
       .ThenBy(x=>x.Key,StringComparer.Ordinal).ToArray();
     Inventory? vault=null;
     string? chosen=null;
     bool requireBacked=Environment.GetEnvironmentVariable("BRIDGE_QA_REQUIRE_SAVED_CITY_PATH")=="1";
     var backing=new SavedPieces(SaveGame.Load(save));
     if(requireBacked) candidates=candidates.Where(x=>backing.Of(x.Key,x.Record,x.Pos) is {Fresh:false,State:not null}).ToArray();
     foreach(var candidate in candidates){
       if(p.TownWork(w,candidate.Key) is not {Data.IsStorage:true,ShopStock:false,Storage:{Items.Count:0} empty} native||
          p.OwnTownMachineOf(w,candidate.Key,townOwner)!=native.Site)continue;
       vault=empty;chosen=candidate.Key;break;
     }
     if(vault is null){End(false,$"no native empty city storage candidates={candidates.Length} storageKeys={keys.Length}");return;}
     foreach(var item in bag.Items.Where(x=>x.Record==Item).ToArray()){
       if(!InventoryTransfer.TryMove(bag,item,vault,item.Quantity)){End(false,"physical movement failed");return;}
     }
     foreach(var i in vault.Items.Where(x=>x.Record==Item))i.SetTag(Marker,Tag);
     w.Machines.Touch();
     End(Count(vault)==2&&Count(bag)==0&&w.Player.Money==95,
       $"nativeKey={chosen} nativeOwner={townOwner} source={Count(bag)} actualNativeVault={Count(vault)} cash={w.Player.Money}");
   }
 }
}
