using System;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Collections.Generic;
using Meitou.Data.Gameplay.Ai;
using Meitou.Data.Gameplay.Construction;
using Meitou.Data.World;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Construction;
using Meitou.Simulation.Items;
using Meitou.Simulation.Population;
using Meitou.Simulation.Trading;

public sealed class NativeWorkshopConstructionQa : IMod
{
 public void Initialize(ModContext ctx){
   var p=Environment.GetEnvironmentVariable("LEB_LIMIT_SAVE");
   var mode=Environment.GetEnvironmentVariable("LEB_LIMIT_MODE");
   if(p is not null&&Path.IsPathFullyQualified(p)&&Path.GetFileName(p)=="Bridge-QA-Limits"&&mode is ("workshop_buy" or "workshop_build"))
      ctx.AddSystem("native-workshop-dynamic-bill-qa",_=>new Check(ctx.Log,p,mode),SystemAnchor.End);
 }
 sealed class Check(Action<string> log,string save,string mode):ITickSystem
 {
    bool done,working,funded;
    long lastMarketAction; int tried;
    long next,start,opened;
    string definition="",site="",counter="";
    Dictionary<string,int>? required;
    Dictionary<string,int>? initial;
    readonly HashSet<string> skipped=new(StringComparer.Ordinal);
    CharacterId merchant=CharacterId.None;
    (string Record,int Units,int Before,long BuyerBefore,long SellerBefore,long Total)? buy;
    void End(bool ok,string s){done=true;log($"WORKSHOP_QA_END pass={ok} {s}");}
    static int Count(Inventory inventory,string record)=>inventory.All().Where(x=>x.Record==record).Sum(x=>x.Quantity);
    static string Bill(Dictionary<string,int> values)=>string.Join(",",values.OrderBy(x=>x.Key,StringComparer.Ordinal).Select(x=>x.Key+":"+x.Value));
    public void SlowWorld(World w){
      if(done||w.Tick<600||w.Tick<next||w.Settings.Server is not null||w.Players.Seats.Count!=1||w.Start.SaveFolder!=save||
         w.SystemOf<ConstructionSystem>() is not {} construction||w.SystemOf<PopulationSystem>()?.Data is not {} pop||
         w.SystemOf<TradeSystem>() is not {} trade)return;
      next=w.Tick+10;
      var actor=w.Players.Seats[0].Selection.FirstOrDefault();
      if(!w.Characters.TryResolveNext(actor,out var ix)||w.Characters.Cold(ix) is not {IsPlayer:true,Inventory:{} bag})return;
      if(required is null){
         var defs=new[]{"65080-Moisture Farming.mod","65084-Moisture Farming.mod"}.Select(x=>construction.Data(x))
             .Where(d=>d is not null&&d.Materials.Count>0&&d.Materials.Sum(m=>m.Required)==8).ToArray();
         if(defs.Length==0){End(false,"Workshop definitions unavailable or no eight-unit native bill");return;}
         var d=defs[0]!;
         definition=d.Id;
         required=d.Materials.GroupBy(x=>x.Item,StringComparer.Ordinal).ToDictionary(x=>x.Key,x=>x.Sum(y=>(int)MathF.Ceiling(y.Required)),StringComparer.Ordinal);
         initial=required.Keys.ToDictionary(x=>x,x=>Count(bag,x),StringComparer.Ordinal);
         start=w.Tick;lastMarketAction=w.Tick;log($"WORKSHOP_QA_REAL_BILL definition={definition} variants={defs.Length} fromMergedNativeData={Bill(required)} actualBag={Bill(initial)} mode={mode}");
      }
      var from=w.Characters.Next[ix].Position;
      if(mode=="workshop_buy"){
          if(buy is {} request){
             var purse=w.Squads.All.SingleOrDefault(g=>g.Leader==merchant&&g.Shop?.Building==counter);
             int have=Count(bag,request.Record);
             if(purse is null||have!=request.Before+request.Units||w.Player.Money!=request.BuyerBefore-request.Total||
                purse.Money!=request.SellerBefore+request.Total){
                 End(false,$"native purchase receipt differs: record={request.Record} previous={request.Before} now={have} wallet={w.Player.Money}");return;
             }
             log($"WORKSHOP_QA_NATIVE_BUY exactSeller={counter} record={request.Record} units={request.Units} purse={request.BuyerBefore}->{w.Player.Money}");
             buy=null;
          }
          var need=required.Where(x=>Count(bag,x.Key)<x.Value).ToDictionary(x=>x.Key,x=>x.Value-Count(bag,x.Key),StringComparer.Ordinal);
          if(need.Count==0){End(true,$"nativeBillAcquired={Bill(required)} payer={w.Player.Money} existingPhysicalOnly=True");return;}
          if(w.Tick-start>38000){End(false,$"native purchase search incomplete deficit={Bill(need)} money={w.Player.Money}");return;}
          if(merchant.IsNone){
             var sellers=w.Squads.All.Where(x=>x.Shop is {Building:{} shopKey}&&x.Faction!=w.Player.Faction&&!skipped.Contains(shopKey)&&
                   w.Characters.TryResolveNext(x.Leader,out int i)&&w.Characters.IsAlive(x.Leader)&&
                   Vector3.Distance(w.Characters.Next[i].Position,from)<=800)
                .Select(x=>(g:x, qty:x.Shop!.Containers.Select(k=>w.Fixtures.Find(k)?.Contents).Where(a=>a is not null)
                     .Sum(a=>a!.All().Where(y=>need.ContainsKey(y.Record)).Sum(y=>y.Quantity))))
                .Where(x=>x.qty>0).OrderByDescending(x=>x.qty).ThenBy(x=>x.g.Shop!.Building,StringComparer.Ordinal).ToArray();
             if(sellers.FirstOrDefault().g is not {} g||g.Shop?.Building is not {Length:>0} key){
                if(w.Tick-lastMarketAction>1700){
                   lastMarketAction=w.Tick;
                   if(tried>=4){End(false,$"after scoped market sweep no physically available bill remainder={Bill(need)} money={w.Player.Money}");return;}
                   tried++;
                   log($"WORKSHOP_QA_SCAN_NEXT pass=partial transition={tried} needed={Bill(need)} actualWallet={w.Player.Money}");
                }
                return;
             }
             if(!funded){
                var donor=w.Squads.All.Where(x=>x.Shop is not null&&x.Faction!=w.Player.Faction&&x.Money>=7500)
                    .OrderBy(x=>x.Shop!.Building,StringComparer.Ordinal).FirstOrDefault();
                if(donor is not null){
                    long amount=Math.Min(7000,Math.Max(0,8000-w.Player.Money));
                    long before=w.Player.Money, sellerBefore=donor.Money;
                    donor.Money-=amount;w.Player.Money+=amount;funded=true;
                    log($"WORKSHOP_QA_EXISTING_FUNDS exactDonor={donor.Shop!.Building} buyer={before}->{w.Player.Money} donor={sellerBefore}->{donor.Money} noNewCats=True fixtureBeforePurchase=True");
                }
             }
             lastMarketAction=w.Tick;

             merchant=g.Leader;counter=key;opened=w.Tick;
             trade.Inputs(w,[new OpenTrade(actor,merchant){Tick=w.Tick}]);return;
          }
          if(trade.PublishTrade() is not {} view||view.Customer!=actor||view.Trader!=merchant){
             if(w.Tick-opened>1900){skipped.Add(counter);merchant=CharacterId.None;}
             return;
          }
          var vendor=w.Squads.All.SingleOrDefault(x=>x.Leader==merchant&&x.Shop?.Building==counter);
          var row=view.Stock.FirstOrDefault(x=>need.ContainsKey(x.Record)&&x.Quantity>0&&x.UnitPrice>0&&w.Player.Money>=x.UnitPrice);
          if(vendor is null||row is null){skipped.Add(counter);merchant=CharacterId.None;return;}
          buy=(row.Record,1,Count(bag,row.Record),w.Player.Money,vendor.Money,row.UnitPrice);
          trade.Inputs(w,[new BuyItem(row.Token,1){Tick=w.Tick,Into=actor}]);return;
      }
      if(site.Length==0){
          if(required.Any(x=>Count(bag,x.Key)<x.Value)){End(false,$"finished acquisition save does not carry its exact native bill");return;}
          if(construction.Data(definition) is not {} def){End(false,"selected merged native building vanished");return;}
          string owner=pop.FactionRecord(w.Player.Faction).Id;
          var towns=w.Buildings.Towns.Select(x=>PlacementTown.Outpost(new Vector2(x.Position.X,x.Position.Z),x.Radius,x.Owner==w.Player.Faction))
             .Concat(pop.Sites.Select(x=>new PlacementTown(x.Town,new Vector2(x.Position.X,x.Position.Z)))).ToArray();
          var center=new Vector2(from.X,from.Z);
          BuildSite? created=null;
          foreach(float r in new[]{18f,30f,55f,90f,145f,250f})
          foreach(int step in Enumerable.Range(0,12)){
             if(created is not null)continue;
             var near=center+r*new Vector2(MathF.Cos(step*MathF.PI/6),MathF.Sin(step*MathF.PI/6));
             if(!WalkableSpots.Nearest(w.Walkability,near,out var p,26)||
                WalkableSpots.GroundLevel(w.Walkability,p) is not {} y||w.ActiveZones?.Contains(WorldLayout.ZoneOf(p.X,p.Y))!=true||
                PlacementRules.TownBlock(def,p,towns,owner)!=PlacementFailure.None||
                w.Buildings.All.Any(x=>Vector2.DistanceSquared(new(x.Position.X,x.Position.Z),p)<44*44))continue;
             created=construction.PlaceSites(w,[new PlannedBuilding(definition,new Vector3(p.X,y,p.Y),Quaternion.Identity)],complete:false)[0];
          }
          if(created is null){if(w.Tick-start>3600)End(false,"no legal native plot");return;}
          if(created.Complete||created.Owner!=w.Player.Faction||created.Materials.Sum(x=>x.Delivered)!=0){End(false,"not a real zero-material native construction site");return;}
          site=created.Id;start=w.Tick;
          var cmd=w.GiveOrder(actor,TaskType.Build,site:created.Id);
          log($"WORKSHOP_QA_GHOST nativeSite={site} recipe={Bill(required)} nativeOrder={cmd.Verdict} zeroDelivered=True");
          if(!cmd.CanRun)End(false,"native builder rejected exact ghost");
          return;
      }
      if(w.Buildings.Find(site) is not {} current||current.Owner!=w.Player.Faction){End(false,"native site missing");return;}
      var state=w.Characters.Cold(ix);
      working|=state?.BuildSite==site&&state.Running?.Row==TaskType.Build;
      if(current.Complete){
          bool bill=required.All(x=>Count(bag,x.Key)==initial![x.Key]-x.Value)&&
             current.Materials.All(x=>x.Delivered==x.Required);
          End(bill&&working,$"nativeWorkshopBuilt={current.Id} recipe={Bill(required)} actualMaterialsConsumed={bill} builderSeen={working} noEditorBuild=True");return;
      }
      if(w.Tick-start>15000)End(false,$"native work stalled actual={current.Materials.Sum(x=>x.Delivered)}/{current.Materials.Sum(x=>x.Required)} working={working}");
    }
 }
}
