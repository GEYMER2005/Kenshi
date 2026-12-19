using System;
using System.Linq;
using LivingEconomyBridge.Meitou;
using Meitou.Data.Fcs;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Items;
using Meitou.Simulation.Production;

namespace LivingEconomyBridge.Market;

internal sealed class WarehouseWaterProbe(Action<string> log, string mode, string exactSave) : ITickSystem
{
    const string Key="18.35:29-rebirth-INGAME/24", Item="1914-gamedata.base";
    bool done;
    static long Count(Inventory? grid)=>grid?.Items.Where(i=>i.Record==Item).Sum(i=>(long)i.Quantity)??0;
    internal static void Register(ModContext c)
    {
        var mode=Environment.GetEnvironmentVariable("BRIDGE_QA_WATER_MODE");
        if(mode!="transfer" && mode!="reload")return;
        if(NativeShopScope.Normalize(Environment.GetEnvironmentVariable("BRIDGE_QA_WATER_SAVE")) is not {} path) return;
        c.AddSystem("warehouse-water",_=>new WarehouseWaterProbe(c.Log,mode,path),SystemAnchor.End);
    }

    public void SlowWorld(World w)
    {
        if(done || w.Tick<180 || w.Settings.Server is not null || w.Players.Seats.Count!=1 ||
            !string.Equals(NativeShopScope.Normalize(w.Start.SaveFolder),exactSave,StringComparison.OrdinalIgnoreCase) ||
            w.SystemOf<ProductionSystem>() is not {} p || w.Fixtures.Find(Key) is null)return;
        var id=ProductionSystem.TownWorkPrefix+Key;
        var m=p.TownWork(w,Key);
        if(m?.Storage is not {} depot || p.TownGoods(id)?.Owner!=23 || p.OwnTownMachineOf(w,Key,23)!=id ||
            !m.Data.IsStorage || !m.Data.Accepts(Item,FcsRecordType.Item))return;
        var players=Enumerable.Range(0,w.Characters.HighWater).Where(n=>w.Characters.Next[n].Alive)
            .Select(n=>w.Characters.Cold(n)).Where(x=>x is {IsPlayer:true,Inventory:not null}).Take(2).ToArray();
        if(players is not [{Inventory: {} source}])return;
        var fixture=w.Fixtures.Find(Key)?.Contents;
        long source0=Count(source),depot0=Count(depot),fixture0=Count(fixture);
        if(mode=="transfer" && source0==1 && depot0==0 && fixture0==0 &&
            source.Items.SingleOrDefault(i=>i.Record==Item) is {} lot &&
            !InventoryTransfer.TryMove(source,lot,depot,1))throw new InvalidOperationException("Move refused");
        long source1=Count(source),depot1=Count(depot),fixture1=Count(fixture);
        bool pass=mode=="transfer"?source0==1 && depot0==0 && source1==0 && depot1==1 && fixture0==0 && fixture1==0:
            source1==0 && depot1==1 && fixture1==0;
        done=true;
        log($"QA_WAREHOUSE_WATER mode={mode} pass={pass} tick={w.Tick} owner=23 player={source0}->{source1} machine={depot0}->{depot1} fixture={fixture0}->{fixture1} alias={ReferenceEquals(depot,fixture)}");
    }
}
