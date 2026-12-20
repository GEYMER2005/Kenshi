using System;
using System.IO;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Items;
using LivingEconomyBridge.Meitou;

namespace LivingEconomyBridge.Market;

// Passive witness. Never treats existing or manufactured shop stock as a verified cargo lot.
internal sealed class CraftedOriginWitness(Action<string> log,string save,string sku):IItemCreatedObserver
{
    readonly long[] counts=new long[4];
    long nextReport=300;
    public void Created(World world,in ItemCreated item)
    {
        if(!Scope(world)||item.Item.Record!=sku||item.Item.Quantity<=0)return;
        var index=(int)item.Kind;
        if(index<0||index>=counts.Length)return;
        counts[index]+=item.Item.Quantity;
        if(item.Kind==ItemCreatedKind.Crafted)
            log($"QA_CRAFT_ORIGIN made sku={sku} units={item.Item.Quantity} tick={world.Tick} source=Crafted");
    }

    bool Scope(World w)=>w.Settings.Server is null && w.Players.Seats.Count==1 &&
        string.Equals(NativeShopScope.Normalize(w.Start.SaveFolder),save,StringComparison.OrdinalIgnoreCase);
    public void SlowWorld(World w)
    {
        if(!Scope(w)||w.Tick<nextReport)return;
        nextReport=w.Tick+900;
        log($"QA_CRAFT_ORIGIN tick={w.Tick} sku={sku} crafted={counts[(int)ItemCreatedKind.Crafted]} "+
            $"shopGenerated={counts[(int)ItemCreatedKind.ShopStock]} spawnKit={counts[(int)ItemCreatedKind.SpawnEquipment]} "+
            $"loot={counts[(int)ItemCreatedKind.Loot]} mutation=none");
    }

    internal static void Register(ModContext c)
    {
        if(NativeShopScope.Normalize(Environment.GetEnvironmentVariable("BRIDGE_CRAFT_ORIGIN_QA_SAVE")) is not {} p ||
           !Path.GetFileName(p).StartsWith("Bridge-QA-",StringComparison.Ordinal) ||
           Environment.GetEnvironmentVariable("BRIDGE_CRAFT_ORIGIN_QA_SKU") is not {Length:>0} key)return;
        c.AddSystem("craft-origin-witness",_=>new CraftedOriginWitness(c.Log,p,key),SystemAnchor.End);
    }
}
