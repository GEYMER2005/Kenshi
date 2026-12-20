using System;
using System.Linq;
using System.Numerics;
using LivingEconomyBridge.Meitou;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Factions;
namespace LivingEconomyBridge.Market;
internal sealed class CatalogUiWitness(Action<string> log,string save,ulong sellerStable):ITickSystem
{
    const string Kit="209-gamedata.base", Water="1914-gamedata.base";
    long? money,credit,kit,water;
    bool done;
    internal static void Register(ModContext c)
    {
        if(NativeShopScope.Normalize(Environment.GetEnvironmentVariable("BRIDGE_UI_WITNESS_SAVE")) is not {} p ||
          !System.IO.Path.GetFileName(p).StartsWith("Bridge-QA-",StringComparison.Ordinal) ||
          !ulong.TryParse(Environment.GetEnvironmentVariable("BRIDGE_UI_WITNESS_SELLER"),out var seller))return;
        c.AddSystem("catalog-ui-witness",_=>new CatalogUiWitness(c.Log,p,seller),SystemAnchor.End);
    }
    public void SlowWorld(World w)
    {
        if(done || w.Tick<180 || w.Settings.Server is not null || w.Players.Seats.Count!=1 ||
           !string.Equals(NativeShopScope.Normalize(w.Start.SaveFolder),save,StringComparison.OrdinalIgnoreCase))return;
        if(w.SystemOf<ScopedCatalogShopPorter>() is not {} shop ||
           shop.VisibleRows.SingleOrDefault(r=>r.Quote.Item==Kit) is not {Offer:{} ka} ||
           shop.VisibleRows.SingleOrDefault(r=>r.Quote.Item==Water) is not {Offer:{} wa})return;
        var id=w.LastingIds.Find(new LastingId(sellerStable));
        var buyer=w.Players.Seats[0].Selection.Distinct().FirstOrDefault();
        if(!w.Characters.TryResolveNext(buyer,out var b) || w.Characters.Cold(b) is not {IsPlayer:true,Inventory:{} bag} ||
           !w.Characters.TryResolveNext(id,out var m) || Vector3.Distance(w.Characters.Next[b].Position,w.Characters.Next[m].Position)>85 ||
           w.Squads.All.SingleOrDefault(q=>q.Leader==id&&q.Shop is not null) is not {} seller)return;
        long bk=NativeFreightRoute.Units(bag,Kit),bw=NativeFreightRoute.Units(bag,Water);
        if(money is null)
        {
            if(ka.Stock.AtCounter!=2||wa.Stock.AtWarehouse!=1)return;
            money=w.Player.Money;credit=seller.Money;kit=bk;water=bw;
            log($"QA_CATALOG_WIDGET_READY wallet={money} credit={credit} kit=2 water=1");return;
        }
        if(w.Player.Money==money&&seller.Money==credit&&bk==kit&&bw==water)return;
        bool pass=w.Player.Money==money-5&&seller.Money==credit+5&&bk==kit+1&&bw==water&&ka.Stock.AtCounter==1&&wa.Stock.AtWarehouse==1;
        done=true;log($"QA_CATALOG_WIDGET_END pass={pass} debit={money-w.Player.Money} credit={seller.Money-credit} kitDelta={bk-kit} waterDelta={bw-water} counterKit={ka.Stock.AtCounter}");
    }
}
