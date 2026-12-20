using System;
using System.Linq;
using LivingEconomyBridge.Meitou;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Items;
using Meitou.Simulation.Production;
namespace LivingEconomyBridge.Market;
internal sealed class MixedDepotProbe(Action<string> log,string save,string mode):ITickSystem
{
    const string A="1-zone18.35-INGAME",B="2-zone18.35-INGAME",Kit="209-gamedata.base",Water="1914-gamedata.base";
    bool done;
    internal static void Register(ModContext c)
    {
        if(NativeShopScope.Normalize(Environment.GetEnvironmentVariable("BRIDGE_MIXED_QA_SAVE")) is not {} p ||
          !System.IO.Path.GetFileName(p).StartsWith("Bridge-QA-",StringComparison.Ordinal) ||
          (Environment.GetEnvironmentVariable("BRIDGE_MIXED_QA_MODE") is not string mode || mode is not ("prepare" or "check" or "negative")))return;
        c.AddSystem("mixed-depot-probe",_=>new MixedDepotProbe(c.Log,p,mode),SystemAnchor.End);
    }
    public void SlowWorld(World w)
    {
        if(done || w.Tick<300 || w.Settings.Server is not null || w.Players.Seats.Count!=1 ||
           !string.Equals(NativeShopScope.Normalize(w.Start.SaveFolder),save,StringComparison.OrdinalIgnoreCase))return;
        if(w.Buildings.Find(A) is not {Complete:true,Owner:23,TownBuilt:true,TownSiteIndex:247} ||
           w.Buildings.Find(B) is not {Complete:true,Owner:23,TownBuilt:true,TownSiteIndex:247} townWarehouse ||
           w.Machines.Find(A) is not {Storage:{} counter})return;
        var machine=w.Machines.Find(B);
        if(mode=="negative" && machine is null && w.SystemOf<ProductionSystem>() is {} prod)
            machine=prod.Ensure(w,townWarehouse);
        if(machine is not {Storage:{} warehouse})return;
        long Count(Inventory g,string item)=>NativeFreightRoute.Units(g,item);
        if(mode=="prepare")
        {
            if(Count(counter,Kit)!=2 || Count(counter,Water)!=0 || Count(warehouse,Kit)!=0 || Count(warehouse,Water)!=1)return;
            var kit=counter.Items.FirstOrDefault(x=>x.Record==Kit&&x.Quantity>0);
            if(kit is null || !InventoryTransfer.TryMove(counter,kit,warehouse,1))
            {done=true;log("QA_MIXED_END mode=prepare pass=False transfer refused");return;}
        }
        else if(Count(counter,Kit)!=1 || (mode=="check" && Count(warehouse,Water)!=1))return;
        var a=Count(counter,Kit);var b=Count(warehouse,Kit);var c=Count(warehouse,Water);var d=Count(counter,Water);
        bool pass=a==1&&d==0&&(mode=="negative"?b==0&&c==0:b==1&&c==1);
        done=true;log($"QA_MIXED_END mode={mode} pass={pass} counter={a}/{d} warehouse={b}/{c} owner=23 wallet={w.Player.Money}");
    }
}
