using System;
using System.Linq;
using System.Numerics;
using Meitou.Simulation.Population;
using LivingEconomyBridge.Meitou;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Factions;
using Meitou.Simulation.Items;
using Meitou.Simulation.Trading;

namespace LivingEconomyBridge.Market;
internal sealed class CatalogStockFixture(Action<string> log,string save):ITickSystem
{
    const string A="1-zone18.35-INGAME",B="2-zone18.35-INGAME", Shop="18.35:17-rebirth-INGAME";
    const string Kit="209-gamedata.base", Water="1914-gamedata.base";
    int native=-1;
    bool done;
    string? last;
    internal static void Register(ModContext c)
    {
        if(NativeShopScope.Normalize(Environment.GetEnvironmentVariable("BRIDGE_QA_CATALOG_FIXTURE")) is not {} p ||
          !System.IO.Path.GetFileName(p).StartsWith("Bridge-QA-",StringComparison.Ordinal))return;
        c.AddSystem("catalog-stock-fixture",_=>new CatalogStockFixture(c.Log,p),SystemAnchor.End);
    }
    void Wait(string reason){if(last!=reason){last=reason;log($"QA_CATALOG_FIXTURE_WAIT {reason}");}}
    public void SlowWorld(World w)
    {
        if(done || w.Tick<180 || w.Settings.Server is not null || w.Players.Seats.Count!=1 ||
           !string.Equals(NativeShopScope.Normalize(w.Start.SaveFolder),save,StringComparison.OrdinalIgnoreCase))return;
        var seller=w.Squads.All.SingleOrDefault(x=>x.Shop?.Building==Shop);
        if(seller?.Shop is not {} shop || seller.Faction!=23 || !w.Characters.TryResolveNext(seller.Leader,out int merchant) ||
           !w.Characters.IsAlive(seller.Leader) || w.SystemOf<TradeSystem>() is not {} trade){Wait("seller unavailable");return;}
        if(w.Buildings.Find(A) is not {Complete:true,Owner:23,TownBuilt:true,TownSiteIndex:247} a ||
           w.Buildings.Find(B) is not {Complete:true,Owner:23,TownBuilt:true,TownSiteIndex:247} b ||
           w.Machines.Find(A) is not {Storage:{} counter} || w.Machines.Find(B) is not {Storage:{} warehouse})
        {Wait("physical counter/warehouse unavailable");return;}
        if(native<0)
        {
            if(w.SystemOf<PopulationSystem>() is not {} pop){Wait("pop missing");return;}
            native=pop.SpawnPlatoon(w,23,"51321-rebirth.mod",247,new Vector2(b.Position.X,b.Position.Z),8,22,money:200,maxMembers:1);
            if(native<0){done=true;log("QA_CATALOG_FIXTURE_END pass=False spawn refused");}
            return;
        }
        if(w.Platoons.Find(native) is not {State:PlatoonState.Loaded} group || w.Squads.Find(group.SquadId) is not {} team ||
           !w.Characters.TryResolveNext(team.Leader,out int pi) || !w.Characters.IsAlive(team.Leader) ||
           w.Characters.Cold(pi) is not {IsPlayer:false,Faction:23,Inventory:{} bag}){Wait("new native porter waiting");return;}
        ulong Porter=w.LastingIds.GetOrGive(team.Leader).Value;
        long Count(Inventory g,string item)=>NativeFreightRoute.Units(g,item);
        var offers=PhysicalLots036.Of(w,trade,shop,seller.HomeInteriorShown,Water,1);
        if(offers.Count==0){Wait($"native water fixture unavailable: shown={seller.HomeInteriorShown} stock={shop.Stock.Items.Count}");return;}
        var water=offers[0];
        var kits=warehouse.Items.Where(x=>x.Record==Kit&&x.Quantity>0).ToArray();
        long vendorBefore=offers.Sum(x=>(long)x.Lot.Quantity);
        if(Count(counter,Kit)!=0||Count(counter,Water)!=0||Count(warehouse,Kit)!=2||Count(warehouse,Water)!=0||
           Count(bag,Water)!=0||ReferenceEquals(water.Grid,counter)||ReferenceEquals(water.Grid,warehouse)){
            done=true;log($"QA_CATALOG_FIXTURE_END pass=False physical starting counts differ counter={Count(counter,Kit)}/{Count(counter,Water)} warehouse={Count(warehouse,Kit)}/{Count(warehouse,Water)} bag={Count(bag,Kit)}/{Count(bag,Water)}");return;
        }
        foreach(var starter in bag.Items.Where(x=>x.Record==Kit&&x.Quantity>0).ToArray())
        {
            if(!InventoryTransfer.TryMove(bag,starter,water.Grid,starter.Quantity))
            {done=true;log("QA_CATALOG_FIXTURE_END pass=False transfer of existing starter kit to unscoped shop refused");return;}
            log("QA_CATALOG_FIXTURE native starter kit transferred to unscoped native shop box");
        }
        foreach(var kit in kits)if(!InventoryTransfer.TryMove(warehouse,kit,counter,kit.Quantity)){
            done=true;log("QA_CATALOG_FIXTURE_END pass=False kit move refused");return;
        }
        if(!InventoryTransfer.TryMove(water.Grid,water.Lot,warehouse,1)){
            done=true;log("QA_CATALOG_FIXTURE_END pass=False water move refused");return;
        }
        long vendorAfter=PhysicalLots036.Of(w,trade,shop,seller.HomeInteriorShown,Water,1).Sum(x=>(long)x.Lot.Quantity);
        bool pass=Count(counter,Kit)==2&&Count(counter,Water)==0&&Count(warehouse,Kit)==0&&Count(warehouse,Water)==1&&vendorAfter==vendorBefore-1;
        var stableSeller=w.LastingIds.GetOrGive(seller.Leader).Value;
        var location=w.Characters.Next[merchant].Position;
        done=true;log(FormattableString.Invariant($"QA_CATALOG_FIXTURE_END pass={pass} seller={stableSeller} porter={Porter} kit=2,0 water=0,1 vendor={vendorBefore}->{vendorAfter} shopX={location.X} shopZ={location.Z} counterX={a.Position.X} counterZ={a.Position.Z} wallet={w.Player.Money}"));
    }
}
