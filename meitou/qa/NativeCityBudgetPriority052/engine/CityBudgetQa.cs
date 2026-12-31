#if LEB_CITY_BUDGET_QA
using System.Runtime.CompilerServices;
using Meitou.Data.Fcs;
using Meitou.Data.World;
using Meitou.Simulation.Ai;
using Meitou.Simulation.Factions;
using Meitou.Simulation.Items;
using Meitou.Simulation.Locks;
using Meitou.Simulation.Population;

namespace Meitou.Simulation.Trading;

// Detached exact one-enterprise contract. Does not allocate money, manipulate the native shopping list, or change prices.
internal static class CityBudgetQa
{
    sealed record Scope(PopulationData Data,CharacterId Buyer,Squad Purse,Squad Seller,TownSite Town,TownBuilding Home,Fixture Counter,Inventory Stock);
    sealed class Registry {public readonly Dictionary<CharacterId,Scope> Entries=[];public int Deferred,Unpriced,Passed;}
    static readonly ConditionalWeakTable<World,Registry> Worlds=new();
    public static bool Enroll(World w,PopulationData data,CharacterId buyer,Squad purse,Squad seller,TownSite town,TownBuilding home,Fixture fixture)
    {
        if(w.Settings.Server is not null||fixture.Contents is not {} stock||buyer.IsNone)return false;
        var r=Worlds.GetOrCreateValue(w);if(r.Entries.Count>=8||r.Entries.ContainsKey(buyer)||r.Entries.Values.Any(s=>ReferenceEquals(s.Purse,purse)))return false;
        var s=new Scope(data,buyer,purse,seller,town,home,fixture,stock);if(!Identity(w,s))return false;r.Entries.Add(buyer,s);return true;
    }
    public static int[] Metrics(World w)=>Worlds.TryGetValue(w,out var r)?[r.Deferred,r.Unpriced,r.Passed]:[0,0,0];
    static bool Identity(World w,Scope s)
    {
        if(!w.Characters.TryResolveNext(s.Buyer,out int slot)||!w.Characters.IsAlive(s.Buyer)||w.Characters.Cold(slot) is not {IsPlayer:false,Faction:var owner,Inventory:{},Medical:{Dead:false},Race:{}} cold||cold.SquadId!=s.Purse.Id||owner!=s.Purse.Faction||owner!=s.Seller.Faction||w.Players.Of(owner)!=null||owner==w.Player.Faction||s.Purse==s.Seller||w.Squads.Find(s.Purse.Id)!=s.Purse||w.Squads.Find(s.Seller.Id)!=s.Seller||s.Purse.Members.Count!=1||s.Purse.Leader!=s.Buyer||s.Seller.Members.Count!=1||!w.Characters.IsAlive(s.Seller.Leader)||s.Purse.Town!=s.Town.Index||s.Seller.Town!=s.Town.Index||s.Data.Sites.Count(t=>ReferenceEquals(t,s.Town))!=1||s.Data.FactionOfSite(s.Town.Index)!=owner||s.Town.Buildings.Count(b=>ReferenceEquals(b,s.Home))!=1||!ReferenceEquals(s.Seller.Ai?.OwnHome??s.Seller.HomeBuilding,s.Home)||s.Seller.Shop is not {} shop||shop.Building!=s.Home.Key||shop.Terms.Site!=s.Town.Index||shop.Terms.Faction!=owner||shop.Containers.Count!=1||shop.Containers[0]!=s.Counter.Id||s.Home.Fixtures.Count(f=>f.Id==s.Counter.Id&&f.SellsToShoppers)!=1||s.Counter.Owner!=owner||s.Counter.Site!=s.Town.Index||s.Counter.Building!=s.Home.Key||s.Counter.Lock is {EffectivelyLocked:true}||w.Fixtures.Find(s.Counter.Id)!=s.Counter||s.Counter.Contents!=s.Stock||s.Stock.Items.Count>64||w.Characters.HighWater>256||w.Squads.All.Count()>64||w.Fixtures.All.Count()>64||w.Machines.All.Count()>64)return false;
        return w.Fixtures.All.Count(f=>ReferenceEquals(f.Contents,s.Stock))==1&&w.Machines.All.All(m=>!ReferenceEquals(m.Storage,s.Stock))&&w.Squads.All.All(q=>!ReferenceEquals(q.Shop?.Stock,s.Stock))&&Enumerable.Range(0,w.Characters.HighWater).All(i=>!ReferenceEquals(w.Characters.Cold(i)?.Inventory,s.Stock)&&!ReferenceEquals(w.Characters.Cold(i)?.Inventory?.Backpack?.Contents,s.Stock));
    }
    static bool KitOrFood(Market market,ItemInstance item,int function)=>item.Type==FcsRecordType.Item&&item.Quantity>0&&!item.Unique&&!item.IsLocked&&item.Lock is null&&item.Mark==StolenMark.None&&item.Contents is null&&item.Charges>0&&float.IsFinite(item.Charges)&&market.Items.Info(item.Record)?.Function==function;
    public static bool Defer(World w,Market market,int buyer,TownBuilding home,Inventory stock,Squad? seller,string site,ItemInstance unit,long price,Squad? purse,bool player,bool shared,int? counter)
    {
        if(!Worlds.TryGetValue(w,out var r)||!r.Entries.TryGetValue(w.Characters.IdOf(buyer),out var s))return false;
        // A registered buyer with changed authority gets no further purchase through the old contract.
        if(!Identity(w,s)||s.Home!=home||s.Stock!=stock||s.Seller!=seller||s.Purse!=purse||s.Counter.Id!=site||player||shared||counter is not null||w.Settings.Server is not null){r.Deferred++;return true;}
        var cold=w.Characters.Cold(buyer)!;var med=cold.Medical!;var race=cold.Race!;var function=market.Items.Info(unit.Record)?.Function??-1;
        bool hungry=!race.IsRobot&&med.Hunger<FeedSystem.HungryBelow&&med.Fed<=0&&!cold.Inventory!.All().Any(i=>KitOrFood(market,i,3));
        bool aid=med.NeedsAid(race,false)&&!cold.Inventory!.All().Any(i=>KitOrFood(market,i,ItemInfo.FirstAidKitFunction));
        // Food is most urgent, then medical provision; both may reserve before any discretionary item.
        // No guessed price if eligible shelf is absent, mixed or external filters are active.
        if(price<=0){r.Unpriced++;r.Deferred++;return true;}
        if(function==3&&hungry){r.Passed++;return false;}
        if(function==ItemInfo.FirstAidKitFunction&&!hungry){r.Passed++;return false;}
        if(!hungry&&!aid){r.Passed++;return false;}
        if(w.TradePriceFilters.Active||price<=0){r.Unpriced++;r.Deferred++;return true;}
        long? Quote(int f){var rows=stock.Items.Where(i=>market.Items.Info(i.Record)?.Function==f).ToArray();if(rows.Length!=1||!KitOrFood(market,rows[0],f))return null;long q=market.StackPrice(rows[0].Quantity==1?rows[0]:rows[0].WithQuantity(1),false,Trader.None,s.Seller.Faction);return q>0?q:null;}
        long? food=hungry?Quote(3):0L,kit=aid&&function!=ItemInfo.FirstAidKitFunction?Quote(ItemInfo.FirstAidKitFunction):0L;
        if(food is null||kit is null){r.Unpriced++;r.Deferred++;return true;}
        if((Int128)s.Purse.Money<(Int128)price+food.Value+kit.Value){r.Deferred++;return true;}
        r.Passed++;return false;
    }
}
#endif
