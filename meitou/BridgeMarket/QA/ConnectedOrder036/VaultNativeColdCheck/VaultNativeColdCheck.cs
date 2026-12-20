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
public sealed class VaultNativeColdCheck : IMod {
 public void Initialize(ModContext ctx){
   var p=Environment.GetEnvironmentVariable("LEB_LIMIT_SAVE");
   var m=Environment.GetEnvironmentVariable("LEB_LIMIT_MODE");
   if(p is not null&&Path.IsPathFullyQualified(p)&&Path.GetFileName(p)=="Bridge-QA-Limits"&&m is ("vault_native_write" or "vault_native_cold"))
     ctx.AddSystem("native-vault-cold-control",_=>new Check(ctx.Log,p,m),SystemAnchor.End);
 }
 sealed class Check(Action<string> log,string save,string mode):ITickSystem {
   const string Marker="bridge-qa-native-cold-control";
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
     if(mode=="vault_native_cold"){
       var found=w.Buildings.All.Where(s=>s.Record==Storage&&s.Id==Environment.GetEnvironmentVariable("BRIDGE_QA_EXPECT_NATIVE_SITE")&&s.Owner==w.Player.Faction&&s.Complete&&!s.Destroyed).Take(2).ToArray();
       if(found.Length!=1){End(false,$"player native site count={found.Length}");return;}
       var site=found[0];
       var machine=w.Machines.Find(site.Id);
       var disk=SaveGame.Load(save);
       if(!disk.Zones.TryGetValue(site.Zone,out var z)||
          z.BuildingList?.Instances.Where(x=>x.Id==site.Id&&x.Target==site.Record).Take(2).ToArray() is not {Length:1} diskSite)
       {End(false,"disk instance missing");return;}
       var states=z.File.Records.Where(x=>diskSite[0].States.Contains(x.StringId)).ToArray();
       int raw=states.Where(x=>x.RecordType==FcsRecordType.InventoryState)
                .SelectMany(x=>SaveInventory.Read(z.File,x)).Where(x=>x.BaseId==Item).Sum(x=>x.Quantity);
       int live=machine?.Storage?.Items.Where(x=>x.Record==Item&&x.TagOf(Marker)==Tag).Sum(x=>x.Quantity)??-1;
       End(raw==2&&live==2&&Count(bag)==0&&w.Player.Money==95,
         $"owner={site.Owner} site={site.Id} coldNative={machine is not null} raw={raw} sameTaggedLive={live} source={Count(bag)} cash={w.Player.Money} noEnsureOrHydration=True");
       return;
     }
     if(w.Player.Money!=95||Count(bag)!=2||bag.Items.Any(x=>x.TagOf(Marker)==Tag))
     {End(false,$"wrong input save cash={w.Player.Money} exactItemUnits={Count(bag)}");return;}
     if(w.SystemOf<ConstructionSystem>() is not {} c||c.Data(Storage) is not {} data)
     {End(false,"native storage record absent");return;}
     var pos=w.Characters.Next[bs].Position;
     var here=new Vector2(pos.X,pos.Z);
     BuildSite? fixture=null;
     foreach(var dist in new[]{85f,130f,175f,220f,265f,320f,380f})
     foreach(var axis in new[]{Vector2.UnitX,Vector2.UnitY,-Vector2.UnitX,-Vector2.UnitY,new Vector2(.707f,.707f),new Vector2(-.707f,.707f),new Vector2(.707f,-.707f),new Vector2(-.707f,-.707f)}){
       if(fixture is not null)continue;
       if(!WalkableSpots.Nearest(w.Walkability,here+dist*axis,out var near,14)||
          WalkableSpots.GroundLevel(w.Walkability,near) is not {} y||MathF.Abs(y-pos.Y)>18||
          w.Buildings.All.Any(x=>Vector2.DistanceSquared(new(x.Position.X,x.Position.Z),near)<55*55))continue;
       var zone=WorldLayout.ZoneOf(near.X,near.Y);
       if(w.ActiveZones?.Contains(zone)!=true)continue;
       fixture=new BuildSite{Id=w.Buildings.NewId(zone,pd.LevelBuildingIds),Record=data.Id,
         Name="QA Native Cold Control",Owner=w.Player.Faction,TownBuilt=false,TownSiteIndex=-1,InNoTown=true,
         Position=new(near.X,y,near.Y),Rotation=Quaternion.Identity,Complete=true,Target=data.Target,Rate=data.Rate,Progress=data.Target,
         Materials=data.Materials.Select(m=>new MaterialSlot(m.Item,m.Required){Delivered=m.Required}).ToArray()};
     }
     if(fixture is null){End(false,"no isolated QA construction footprint");return;}
     w.Buildings.Add(fixture);
     if(p.Ensure(w,fixture) is not {Data.IsStorage:true,ShopStock:false,Storage:{Items.Count:0} vault}){
       End(false,"native empty storage registration failed");return;
     }
     foreach(var item in bag.Items.Where(x=>x.Record==Item).ToArray()){
       if(!InventoryTransfer.TryMove(bag,item,vault,item.Quantity)){End(false,"physical movement failed");return;}
     }
     foreach(var i in vault.Items.Where(x=>x.Record==Item))i.SetTag(Marker,Tag);
     w.Machines.Touch();
     End(Count(vault)==2&&Count(bag)==0&&w.Player.Money==95,
       $"site={fixture.Id} worldRecord={fixture.Record} playerOwner={fixture.Owner} source={Count(bag)} actualNativeVault={Count(vault)} cash={w.Player.Money}");
   }
 }
}
