#if LEB_NATIVE_PAID_FLOW_AUDIT
using System.Security.Cryptography;
using System.Text.Json;
using System.Numerics;
using Meitou.Simulation;
using Meitou.Simulation.Items;
using Meitou.Simulation.Trading;

namespace LivingEconomyBridge.Meitou;

// Pure, unregistered reconciliation contract. A future trusted native collector must supply
// the exact bound authority and cuts; this class is not a native event, payment or sink.
internal sealed class NativePaidFlowAudit052
{
    internal enum Route { AlreadyCountedNativeDelivered, EligibleConsumedOnly }
    internal sealed record Receipt(string Town,string Item,long Tick,long Hour,int Buyer,int Seller,
        CharacterId Actor,string Grid,string Variant,int Units,long Cats,Route Intake);
    internal sealed record Binding(string Town,string Building,string Counter,
        int Owner,int Buyer,int Seller,CharacterId Actor,CharacterId[] Members,
        object World,object Home,object BuyerPurse,object SellerPurse,
        Inventory Bag, IReadOnlyDictionary<string,Inventory> Grids);
    internal sealed record Row(string Record,string Variant,int Units,ItemInstance Object,string Section,int X,int Y,bool Rotated);
    internal sealed record Cut(long Tick,long Hour,Binding Native,Vector3 Position,long NextBuy,
        long BuyerMoney,long SellerMoney,long PlayerMoney,Row[] BagRows,Dictionary<string,Row[]> GridRows);

    const int MaxCandidates=64, MaxCallbacks=256, MaxGrids=16, MaxRows=512;
    readonly Dictionary<CharacterId,Cut> candidates=new();
    readonly List<TradeSale> callbacks=new();
    readonly Dictionary<Receipt,object> issued=new(ReferenceEqualityComparer.Instance);
    long issuedTick=-1;
    long started=-1;
    bool stopped=true, invalid;

    static bool Key(string k)=>CityFlow.ValidKey(k);
    static bool Finite(Vector3 v)=>float.IsFinite(v.X)&&float.IsFinite(v.Y)&&float.IsFinite(v.Z);
    static string VariantOf(ItemInstance i)=>Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(
        new{i.Record,i.Type,i.ItemFunction,i.Quality,i.Level,i.MaterialId,i.CompanyId,i.ColourId,i.Tags,i.ModTag,
            i.Crafter,i.CrafterClan,i.CrafterPlayers,i.Uniform,i.Width,i.Height,i.StackLimit,i.Charges,i.MaxCharges,i.Mark,i.DyeEnabled,i.LimbDamage,i.LimbWear,i.LimbStun,i.EquipmentSection,i.AttachSlot,i.IsFood})));
    static bool Valid(ItemInstance i)=>Key(i.Record)&&i.Quantity>0&&!i.Death&&!i.Unique&&!i.IsLocked&&!i.LockedOn&&
        i.Lock is null&&i.Contents is null&&i.Mark.Equals(StolenMark.None)&&float.IsFinite(i.Quality)&&float.IsFinite(i.Charges)&&float.IsFinite(i.MaxCharges)&&float.IsFinite(i.LimbDamage)&&float.IsFinite(i.LimbWear)&&float.IsFinite(i.LimbStun);
    static Row[]? Rows(Inventory grid)
    {
        var items=grid.All().Take(MaxRows+1).ToArray();
        return items.Length<=MaxRows&&items.All(Valid)&&items.Distinct(ReferenceEqualityComparer.Instance).Count()==items.Length
            ? items.Select(i=>new Row(i.Record,VariantOf(i),i.Quantity,i,i.Section,i.X,i.Y,i.Rotated)).ToArray():null;
    }
    static bool ValidBinding(Binding b)=>Key(b.Town)&&Key(b.Building)&&Key(b.Counter)&&
        b.Owner>=0&&b.Buyer>=0&&b.Seller>=0&&b.Buyer!=b.Seller&&b.Actor!=CharacterId.None&&
        b.Members.Length is >=1 and <=16&&b.Members.Contains(b.Actor)&&b.Members.Distinct().Count()==b.Members.Length&&
        !ReferenceEquals(b.BuyerPurse,b.SellerPurse)&&b.Grids.Count is >=1 and <=MaxGrids&&
        b.Grids.Keys.All(Key)&&b.Grids.ContainsKey(b.Counter)&&
        b.Grids.Values.Append(b.Bag).Distinct(ReferenceEqualityComparer.Instance).Count()==b.Grids.Count+1;

    // This captures only native inventory content. No caller assertion is accepted as evidence
    // of live town/owner/AI/purse authority; those must be bound by the future collector.
    internal static Cut? Capture(long tick,long hour,Binding b,Vector3 position,long nextBuy,long buyer,long seller,long player)
    {
        if(tick<0||hour is <0 or >int.MaxValue||!ValidBinding(b)||!Finite(position)||nextBuy<=0||
            buyer<0||seller<0||player<0||Rows(b.Bag) is not {} bag)return null;
        var grids=new Dictionary<string,Row[]>(StringComparer.Ordinal);var itemIdentities=new HashSet<ItemInstance>(ReferenceEqualityComparer.Instance);foreach(var row in bag)if(!itemIdentities.Add(row.Object))return null;
        foreach(var g in b.Grids)
        {
            if(Rows(g.Value) is not {} rows||rows.Any(row=>!itemIdentities.Add(row.Object)))return null;
            grids.Add(g.Key,rows);
        }
        // Detach mutable membership/map state from the candidate snapshot.
        var frozen=b with {Members=b.Members.ToArray(),Grids=b.Grids.ToDictionary(x=>x.Key,x=>x.Value,StringComparer.Ordinal)};
        return new(tick,hour,frozen,position,nextBuy,buyer,seller,player,bag,grids);
    }
    static bool Same(Binding a,Binding b)=>a.Town==b.Town&&a.Building==b.Building&&a.Counter==b.Counter&&
        a.Owner==b.Owner&&a.Buyer==b.Buyer&&a.Seller==b.Seller&&a.Actor==b.Actor&&a.Members.SequenceEqual(b.Members)&&
        ReferenceEquals(a.World,b.World)&&ReferenceEquals(a.Home,b.Home)&&ReferenceEquals(a.BuyerPurse,b.BuyerPurse)&&
        ReferenceEquals(a.SellerPurse,b.SellerPurse)&&ReferenceEquals(a.Bag,b.Bag)&&a.Grids.Count==b.Grids.Count&&
        a.Grids.All(g=>b.Grids.TryGetValue(g.Key,out var exact)&&ReferenceEquals(g.Value,exact));
    static long Qty(Row[] rows,string item,string variant)=>rows.Where(r=>r.Record==item&&r.Variant==variant).Sum(r=>(long)r.Units);
    static bool Delta(Row[] prior,Row[] next,string item,string variant,int delta)
    {
        var keys=prior.Concat(next).Select(x=>(x.Record,x.Variant)).Distinct();
        return keys.All(k=>Qty(next,k.Record,k.Variant)-Qty(prior,k.Record,k.Variant)==(k==(item,variant)?delta:0))
            &&(delta==0||Qty(next,item,variant)-Qty(prior,item,variant)==delta)
            &&SameRows(prior.Where(x=>x.Record!=item||x.Variant!=variant).ToArray(),
                next.Where(x=>x.Record!=item||x.Variant!=variant).ToArray());
    }
    static bool SameObjectCell(Row a,Row b)=>ReferenceEquals(a.Object,b.Object)&&a.Record==b.Record&&a.Variant==b.Variant&&
        a.Section==b.Section&&a.X==b.X&&a.Y==b.Y&&a.Rotated==b.Rotated;
    static bool SameRows(Row[] a,Row[] b)=>a.Length==b.Length&&a.All(x=>b.Count(y=>
        SameObjectCell(x,y)&&x.Units==y.Units)==1);
    // Stock NpcTrade.Buy calls TradeSystem.Take(stock, chosen, 1): the selected
    // exact stack is reduced by one in place, or removed if it was a singleton.
    // A replacement/split/reinserted same-variant remainder or cell drift is
    // not that native adjacent operation, regardless of aggregate quantity.
    static bool ExactShelfDebit(Row[] prior,Row[] next,string item,string variant)
    {
        var before=new Dictionary<ItemInstance,Row>(ReferenceEqualityComparer.Instance);
        var after=new Dictionary<ItemInstance,Row>(ReferenceEqualityComparer.Instance);
        foreach(var row in prior)if(!before.TryAdd(row.Object,row))return false;
        foreach(var row in next)if(!after.TryAdd(row.Object,row)||!before.ContainsKey(row.Object))return false;
        int debited=0;
        foreach(var row in prior)
        {
            bool selected=row.Record==item&&row.Variant==variant;
            if(!after.TryGetValue(row.Object,out var current))
            {
                if(!selected||row.Units!=1||++debited>1)return false;
            }
            else
            {
                if(!SameObjectCell(row,current))return false;
                if(current.Units==row.Units)continue;
                if(!selected||row.Units-current.Units!=1||current.Units<=0||++debited>1)return false;
            }
        }
        return debited==1;
    }
    static bool SameTerminal(Cut a,Cut b)=>a.Tick==b.Tick&&a.Hour==b.Hour&&Same(a.Native,b.Native)&&
        a.Position==b.Position&&a.BuyerMoney==b.BuyerMoney&&a.SellerMoney==b.SellerMoney&&a.PlayerMoney==b.PlayerMoney&&
        SameRows(a.BagRows,b.BagRows)&&a.GridRows.Count==b.GridRows.Count&&a.GridRows.All(g=>b.GridRows.TryGetValue(g.Key,out var rows)&&SameRows(g.Value,rows));

    // Arm only once per monotonically increasing tick. No sampling across unload, missed tick,
    // oversized candidate sets or multiple authorized sale cuts for one actor.
    internal bool Begin(long priorTick,IEnumerable<Cut> cuts)
    {
        if(!stopped||priorTick<0||priorTick<=started||priorTick==long.MaxValue)return false;
        started=priorTick;stopped=false;invalid=false;candidates.Clear();callbacks.Clear();issued.Clear();issuedTick=-1;
        foreach(var cut in cuts.Take(MaxCandidates+1))
        {
            if(cut.Tick!=priorTick||candidates.Count==MaxCandidates||!candidates.TryAdd(cut.Native.Actor,cut))
            {invalid=true;break;}
        }
        return !invalid;
    }
    internal void Callback(in TradeSale sale)
    {
        if(stopped)return;
        if(sale.Tick!=started+1||callbacks.Count>=MaxCallbacks){invalid=true;return;}
        callbacks.Add(sale);
    }
    static bool Touches(in TradeSale a,int buyer,int seller)=>a.Buyer.Squad==buyer||a.Buyer.Squad==seller||
        a.Seller.Squad==buyer||a.Seller.Squad==seller;
    static Receipt? Reconcile(Cut before,Cut after,Cut end,in TradeSale sale)
    {
        var n=before.Native;
        if(sale.Kind!=TradeSaleKind.Shopping||sale.Buyback||sale.Units!=1||sale.Price<=0||!Key(sale.Record)||
            sale.Tick!=before.Tick+1||after.Tick!=sale.Tick||end.Tick!=sale.Tick||after.Hour<before.Hour||after.Hour>before.Hour+1||
            sale.Buyer.Character!=n.Actor||sale.Buyer.Squad!=n.Buyer||sale.Seller.Squad!=n.Seller||sale.Seller.Character!=CharacterId.None||
            sale.Buyer.Faction!=n.Owner||sale.Seller.Faction!=n.Owner||!n.Grids.ContainsKey(sale.Site)||!Same(n,after.Native)||!SameTerminal(after,end)||
            before.NextBuy>sale.Tick||after.NextBuy!=before.NextBuy||end.NextBuy<=sale.Tick||Vector3.Distance(before.Position,after.Position)>1||
            before.BuyerMoney<sale.Price||before.SellerMoney>long.MaxValue-sale.Price||
            after.BuyerMoney!=before.BuyerMoney-sale.Price||after.SellerMoney!=before.SellerMoney+sale.Price||
            before.PlayerMoney!=after.PlayerMoney)return null;
        string soldGrid=sale.Site;var stock=before.GridRows[soldGrid];var afterStock=after.GridRows[soldGrid];string item=sale.Record;
        var variants=stock.Where(r=>r.Record==item).Select(r=>r.Variant).Distinct().Take(2).ToArray();
        if(variants is not [var variant]||!Delta(stock,afterStock,item,variant,-1)||!ExactShelfDebit(stock,afterStock,item,variant)||
            before.GridRows.Any(g=>g.Key!=soldGrid&&!SameRows(g.Value,after.GridRows[g.Key])))return null;
        if(sale.Delivered)
        {
            if(Qty(before.BagRows,item,variant)!=0||!Delta(before.BagRows,after.BagRows,item,variant,1)||
                after.BagRows.Where(r=>r.Record==item&&r.Variant==variant).ToArray() is not [{Units:1} retained]||before.GridRows.Values.SelectMany(rows=>rows).Concat(before.BagRows).Any(r=>ReferenceEquals(r.Object,retained.Object)))return null;
        }
        else if(!SameRows(before.BagRows,after.BagRows))return null;
        return new(n.Town,item,sale.Tick,after.Hour,n.Buyer,n.Seller,n.Actor,soldGrid,variant,1,sale.Price,
            sale.Delivered?Route.AlreadyCountedNativeDelivered:Route.EligibleConsumedOnly);
    }

    // All callback sources have to be collected, including legacy delivered/non-shopping events.
    // Close only after native serial systems complete and independently re-read actual objects.
    // One callback touching either purse per tick; ambiguous parallel sale is lost, not guessed.
    // Exact one-use warm ticket from this observer, never an equivalent DTO or old archive.
    internal bool Take(Receipt receipt,long currentNativeTick,object nativeWorld)=>stopped&&currentNativeTick==issuedTick&&
        issued.TryGetValue(receipt,out var exact)&&ReferenceEquals(exact,nativeWorld)&&issued.Remove(receipt);

    internal IReadOnlyList<Receipt> Close(long tick,IEnumerable<(Cut Callback,Cut End)> cuts)
    {
        if(stopped)return [];
        stopped=true;
        if(invalid||tick!=started+1)return [];
        var attempts=cuts.Take(MaxCandidates+1).ToArray();
        if(attempts.Length>MaxCandidates||attempts.Select(x=>x.Callback.Native.Actor).Distinct().Count()!=attempts.Length)return [];
        var result=new List<Receipt>();
        foreach(var (after,end) in attempts)
        {
            if(!candidates.TryGetValue(after.Native.Actor,out var before))continue;
            var matching=callbacks.Where(s=>Touches(s,before.Native.Buyer,before.Native.Seller)).Take(2).ToArray();
            if(matching is [var sale]&&Reconcile(before,after,end,sale) is {} receipt){result.Add(receipt);issued.Add(receipt,before.Native.World);}
        }
        issuedTick=tick;
        return result.AsReadOnly();
    }
}
#endif
