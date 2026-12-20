using System;
using System.Linq;
using Meitou.Simulation;
using Meitou.Simulation.Items;
using Meitou.Simulation.Population;

namespace LivingEconomyBridge.ConnectedOrder;

/// Public live registries only, not a proof about inventories in unloaded saves.
/// Durable order identity and previous physical movement must be proven separately.
internal static class NativeCustodyScan
{
    internal static bool OtherLive(World w,string ns,string tag,int? exceptCarrierSlot=null)
    {
       bool Item(ItemInstance i)=>i.TagOf(ns)==tag||i.Contents?.All().Any(x=>x.TagOf(ns)==tag)==true;
       bool Grid(Inventory g)=>g.All().Any(x=>x.TagOf(ns)==tag);
       if(w.Machines.All.Any(x=>x.Storage is {} storage&&Grid(storage))||
          w.Fixtures.All.Any(x=>x.Contents is {} inv&&Grid(inv))||
          w.GroundItems.All.Any(x=>Item(x.Item))||
          w.Players.Seats.Any(x=>x.Held is {} held&&Item(held.Item))||
          w.Squads.All.Any(x=>x.Shop?.Stock is {} stock&&Grid(stock)))return true;
       var table=w.Characters;
       for(int slot=0;slot<table.Next.Length;slot++){
          if(table.Cold(slot) is not {} cold)continue;
          if(cold.Mouth is {} mouth&&Item(mouth))return true;
          if(slot!=exceptCarrierSlot&&cold.Inventory is {} inv&&Grid(inv))return true;
       }
       return false;
    }

    /// The unguarded actor-inventory beta permits only passive trade items.
    /// Edibles, medical/tool charges and unknown categories need native
    /// selectors that protect the exact leased lot before they can be enabled.
    internal static bool CanEnterUnguardedPorterInventory(PopulationData p,CharacterCold carrier,ItemInstance item)
    {
       if(p.Items.Info(item.Record) is not {TradeItem:true} data||data.Type!=item.Type||
          item.IsFood||carrier.Race is not {} race||race.SpecialFood.Contains(item.Record)||
          item.ItemFunction is (FeedSystem.FoodFunction or FeedSystem.RawFoodFunction or FeedSystem.LimbFunction or
             ItemInfo.FirstAidKitFunction or ItemInfo.SplintKitFunction or ItemInfo.RobotKitFunction)||
          item.Charges>1||item.MaxCharges>1)return false;
       return item.ItemFunction==0;
    }
}
