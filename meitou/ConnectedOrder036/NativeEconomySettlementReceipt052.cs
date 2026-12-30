#if LEB_PHYSICAL_RECEIPT_AUDIT
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Meitou.Data.World;
using Meitou.Simulation;
using Meitou.Simulation.Carrying;
using Meitou.Simulation.Factions;
using Meitou.Simulation.Items;
using Meitou.Simulation.Population;

namespace LivingEconomyBridge.ConnectedOrder;

// Detached facts from native inventories. Relevant variant quantities must change exactly;
// every unrelated live object/grid and its recorded fields must remain unchanged.
internal static class PhysicalEconomyReceiptChecks052
{
    const string Ns=PreparedNativeCarriedSettlement.CustodyNamespace;
    internal sealed record Pattern(string Record,string Tag,string Plain,string Marked);
    internal sealed record ItemRow(Inventory Grid,ItemInstance Native,Inventory? Contents,string Record,string Tag,string? Variant,int Quantity,string Other);
    internal sealed record GridRow(Inventory Native,int Width,int Height,int StackMinimum,float StackMultiplier,bool Limited);
    internal sealed record GridCut(Inventory Root,GridRow[] Grids,ItemRow[] Rows);
    internal static Pattern? PatternOf(CarriedCheckoutEnvelope.Offer offer,ItemInstance observed)
    {
        if(observed.Record!=offer.Record||offer.Order==Guid.Empty||!string.IsNullOrEmpty(observed.TagOf(Ns))||
            PlainGoodsIdentity.CopyExact(observed) is not {} detached||PreparedNativeCarriedSettlement.Variant(detached) is not {} plain)return null;
        string tag=offer.Order.ToString("N");detached.SetTag(Ns,tag);
        return PreparedNativeCarriedSettlement.Variant(detached)==offer.Variant?new(offer.Record,tag,plain,offer.Variant):null;
    }
    internal static GridCut? Read(Inventory root)
    {
        var grids=new List<GridRow>();var rows=new List<ItemRow>();
        var knownGrids=new HashSet<Inventory>(ReferenceEqualityComparer.Instance);var knownItems=new HashSet<ItemInstance>(ReferenceEqualityComparer.Instance);
        bool Scan(Inventory grid,int depth)
        {
            if(depth>4||grids.Count>=64||!knownGrids.Add(grid))return false;
            if(!float.IsFinite(grid.StackBonusMult))return false;
            grids.Add(new(grid,grid.Width,grid.Height,grid.StackBonusMinimum,grid.StackBonusMult,grid.Limited));
            foreach(var item in grid.Items)
            {
                if(item.Quantity<=0||rows.Count>=2048||!knownItems.Add(item)||string.IsNullOrEmpty(item.Record))return false;
                string other;string? variant;
                try{variant=PreparedNativeCarriedSettlement.Variant(item);other=JsonSerializer.Serialize(new{item.Record,item.Type,item.MaterialId,item.CompanyId,item.ColourId,item.Tags,item.Mark,item.Level,
                    item.Quality,item.Crafter,item.CrafterClan,item.CrafterPlayers,item.Uniform,item.ItemFunction,item.Charges,item.MaxCharges,
                    item.LimbDamage,item.LimbWear,item.LimbStun,item.Rotated,item.Width,item.Height,item.StackLimit,item.Quantity,item.Section,item.X,item.Y,
                    item.Unique,item.Death,item.IsLocked,item.LockedOn});}
                catch(Exception e)when(e is ArgumentException or JsonException or InvalidOperationException){return false;}
                rows.Add(new(grid,item,item.Contents,item.Record,item.TagOf(Ns),variant,item.Quantity,other));
                if(item.Contents is {} children&&!Scan(children,depth+1))return false;
            }
            return true;
        }
        return Scan(root,0)?new(root,grids.ToArray(),rows.ToArray()):null;
    }
    static bool Plain(ItemRow row,Pattern p)=>row.Record==p.Record&&string.IsNullOrEmpty(row.Tag)&&row.Variant==p.Plain;
    static bool Marked(ItemRow row,Pattern p)=>row.Record==p.Record&&row.Tag==p.Tag&&row.Variant==p.Marked;
    static bool BadClaim(GridCut cut,Pattern p)=>cut.Rows.Any(x=>x.Tag==p.Tag&&!Marked(x,p));
    internal static long PlainCount(GridCut x,Pattern p)=>x.Rows.Where(r=>Plain(r,p)).Sum(r=>(long)r.Quantity);
    internal static long MarkedCount(GridCut x,Pattern p)=>x.Rows.Where(r=>Marked(r,p)).Sum(r=>(long)r.Quantity);
    internal static bool Distinct(params GridCut[] cuts)
    {
        var keys=new HashSet<Inventory>(ReferenceEqualityComparer.Instance);var rows=new HashSet<ItemInstance>(ReferenceEqualityComparer.Instance);
        return cuts.All(c=>c.Grids.All(g=>keys.Add(g.Native))&&c.Rows.All(r=>rows.Add(r.Native)));
    }
    static bool Stable(ItemRow x,ItemRow y)=>ReferenceEquals(x.Native,y.Native)&&ReferenceEquals(x.Grid,y.Grid)&&ReferenceEquals(x.Contents,y.Contents)&&x.Other==y.Other;
    internal static bool Delta(GridCut before,GridCut after,Pattern p,int plainDelta,int markedDelta)
    {
        if(!ReferenceEquals(before.Root,after.Root)||!before.Grids.SequenceEqual(after.Grids)||BadClaim(before,p)||BadClaim(after,p)||
            PlainCount(after,p)-PlainCount(before,p)!=plainDelta||MarkedCount(after,p)-MarkedCount(before,p)!=markedDelta)return false;
        // If a tracked group should not move, keep its individual actual live rows too.
        bool Changed(ItemRow r)=>plainDelta!=0&&Plain(r,p)||markedDelta!=0&&Marked(r,p);
        var retained=before.Rows.Where(x=>!Changed(x)).ToArray();var actual=after.Rows.Where(x=>!Changed(x)).ToArray();
        return retained.Length==actual.Length&&retained.All(x=>actual.Count(y=>Stable(x,y))==1);
    }
    internal static bool SameClaim(GridCut witnessed,GridCut current,Pattern pattern)
    {
        if(!ReferenceEquals(witnessed.Root,current.Root)||BadClaim(witnessed,pattern)||BadClaim(current,pattern))return false;
        var a=witnessed.Rows.Where(r=>Marked(r,pattern)).ToArray();var b=current.Rows.Where(r=>Marked(r,pattern)).ToArray();
        return a.Length>0&&a.Length==b.Length&&a.All(x=>b.Count(y=>ReferenceEquals(x.Native,y.Native)&&ReferenceEquals(x.Grid,y.Grid)&&x.Quantity==y.Quantity&&x.Variant==y.Variant)==1);
    }
    internal static bool Transition(BusinessCustodyEnvelope.Snapshot before,BusinessCustodyEnvelope.Snapshot after,
        Guid id,BusinessCustodyEnvelope.Stage from,BusinessCustodyEnvelope.Stage to,out BusinessCustodyEnvelope.Row next)
    {
        next=null!;
        if(before.Schema!=1||after.Schema!=1||before.Lineage!=after.Lineage||before.Buyer!=after.Buyer||before.Revision<0||before.Revision==long.MaxValue||after.Revision!=before.Revision+1||
            before.Orders.Length!=after.Orders.Length||before.Orders.Where(x=>x.Offer.Order!=id).SequenceEqual(after.Orders.Where(x=>x.Offer.Order!=id))==false||
            before.Orders.Where(x=>x.Offer.Order==id).Take(2).ToArray() is not [var prior]||prior.Phase!=from||
            after.Orders.Where(x=>x.Offer.Order==id).Take(2).ToArray() is not [var current]||current.Phase!=to||
            (prior with{Phase=to,Physical=current.Physical})!=current)return false;
        if(current.Physical is not {} actual||actual.Original!=current.Offer||actual.Carrier!=current.Porter||actual.Origin?.Site!=current.OriginalDepot||CarriedCheckoutEnvelope.Encode(actual) is null)return false;
        if(to==BusinessCustodyEnvelope.Stage.InTransit&&current.Physical is not {Status:CarriedCheckoutEnvelope.Stage.InTransit,Revision:0})return false;
        if(to==BusinessCustodyEnvelope.Stage.Paid&&(prior.Physical is not {} p||current.Physical is not {Status:CarriedCheckoutEnvelope.Stage.Paid,Paid:{}} f||
            CarriedCheckoutEnvelope.Encode(p) is null||p.Revision==long.MaxValue||f.Revision!=p.Revision+1||f.Origin!=p.Origin||f.Tag!=p.Tag||f.Carrier!=p.Carrier||f.Tick<p.Tick))return false;
        next=current;return true;
    }
    internal static bool Amounts(long buyerBefore,long buyerAfter,long sellerBefore,long sellerAfter,
        long porterBefore,long porterAfter,bool porterAccountIsSeller,long total)
        => total>0&&buyerBefore>=total&&buyerAfter==buyerBefore-total&&sellerBefore>=0&&sellerBefore<=long.MaxValue-total&&sellerAfter==sellerBefore+total&&
          (porterAccountIsSeller?porterBefore==sellerBefore&&porterAfter==sellerAfter:porterBefore==porterAfter);
}

// A receipt is transferable only by the exact process-local object once. A hash, clone,
// deserialized record or a cold terminal row alone is not a new economy event.
internal sealed class PhysicalReceiptInbox052<T> where T:class
{
    readonly Dictionary<string,T> pending=new(StringComparer.Ordinal);
    readonly HashSet<string> seen=new(StringComparer.Ordinal);
    internal bool Publish(string key,T value)
    {
        if(string.IsNullOrEmpty(key)||seen.Count>=96||!seen.Add(key))return false;
        pending.Add(key,value);return true;
    }
    internal bool Consume(string key,T actual)
    {
        if(!pending.TryGetValue(key,out var expected)||!ReferenceEquals(actual,expected))return false;
        pending.Remove(key);return true;
    }
}
/// Default-off read-only witness. It neither owns an order nor authorizes settlement.
/// A caller must bracket the already-fenced physical pickup and later settlement on
/// the same actual world serial tick. No engine TradeObserver event is fabricated.
internal sealed class NativeEconomySettlementReceipt052(World world,FencedBusinessTransactions journal,string exactSave)
{
    internal sealed record Receipt(string ReceiptId,string Lineage,Guid Order,long JournalRevision,long NativeTick,long LogicalTick,
        string Town,string Business,string Counter,string Owner,string Record,string Variant,int Units,long UnitPrice,long Total,
        ulong Buyer,ulong Seller,ulong Porter,CarriedCheckoutEnvelope.NativeOrigin Origin,
        long BuyerBefore,long BuyerAfter,long SellerBefore,long SellerAfter);
    sealed record Cut(BusinessCustodyEnvelope.Snapshot Journal,BusinessCustodyEnvelope.Row Row,long Tick,long Logical,
        string Town,CarriedCheckoutEnvelope.NativeOrigin Origin,CharacterId Buyer,CharacterId Seller,CharacterId Porter,int PorterSlot,
        Squad SellerAccount,Squad PorterAccount,long BuyerCash,long SellerCash,long PorterCash,
        PhysicalEconomyReceiptChecks052.GridCut Source,PhysicalEconomyReceiptChecks052.GridCut BuyerBag,PhysicalEconomyReceiptChecks052.GridCut PorterBag);
    sealed record Bracket(Guid Order,PhysicalEconomyReceiptChecks052.Pattern Pattern,Cut Before,bool Pickup);
    sealed record PickupWitness(PhysicalEconomyReceiptChecks052.Pattern Pattern,Cut After);
    readonly Dictionary<Guid,PickupWitness> pickups=[];
    readonly HashSet<Guid> completed=[];
    readonly HashSet<Guid> refused=[];
    readonly PhysicalReceiptInbox052<Receipt> inbox=new();
    Bracket? bracket;
    internal string? LastRefusal {get;private set;}
    bool Fail(string reason){LastRefusal=reason;return false;}
    bool Available(Guid id)=>id!=Guid.Empty&&!completed.Contains(id)&&!refused.Contains(id)&&pickups.Count+completed.Count+refused.Count<96;
    long? Logical()
    {double value=world.GameHours*3600.0;return double.IsFinite(value)&&value>=0&&value<long.MaxValue?(long)Math.Floor(value):null;}
    bool Scope()=>world.Characters.Phase==TablePhase.SlowWorld&&world.Settings.Server is null&&!world.PerPlayerVendorCats&&world.Players.Seats.Count==1&&
        world.Players.Seats[0].Held is null&&Path.IsPathFullyQualified(exactSave)&&string.Equals(world.Start.SaveFolder,exactSave,
            OperatingSystem.IsWindows()?StringComparison.OrdinalIgnoreCase:StringComparison.Ordinal);
    static bool Finite(Vector3 v)=>float.IsFinite(v.X)&&float.IsFinite(v.Y)&&float.IsFinite(v.Z);
    bool Ready(Vector3 v)
    {
        if(!Finite(v))return false;
        var z=WorldLayout.ZoneOf(v.X,v.Z);
        return world.ActiveZones?.Contains(z)==true&&world.LoadedZones?.Contains(z)==true&&world.RequestedZones?.Contains(z)==true&&
            !world.Walkability.AwaitsMesh(v.X,v.Z);
    }
    bool Floor(Vector3 v)=>Ready(v)&&world.Walkability.IsOnSurface(v.X,v.Z,v.Y)&&world.Walkability.FloorNear(v.X,v.Z,v.Y,4) is {} f&&Finite(f)&&Vector3.Distance(f,v)<=4;
    bool Contact(Vector3 a,Vector3 b,float y)=>Finite(a)&&Finite(b)&&Vector3.DistanceSquared(a,b)<=55*55&&MathF.Abs(a.Y-b.Y)<=y&&
        string.Equals(world.Walkability.InteriorNear(a,8),world.Walkability.InteriorNear(b,8),StringComparison.Ordinal);
    bool Actor(ulong durable,bool player,out CharacterId actor,out int slot,out CharacterCold cold)
    {
        slot=-1;cold=null!;actor=world.LastingIds.Find(new(durable));
        if(durable==0||actor.IsNone||!world.Characters.TryResolveNext(actor,out slot)||!world.Characters.IsAlive(actor)||
           world.Characters.Cold(slot) is not {Medical:{Dead:false,Incapacitated:false},Inventory:{},IsImprisoned:false,InCombat:false,Fleeing:false} c||
           c.IsPlayer!=player||c.LastingId.Value!=durable||!c.Carrying.IsNone||!c.CarriedBy.IsNone||CarrySystem.Asleep(world.Characters,slot)||!Floor(world.Characters.Next[slot].Position))return false;
        cold=c;return true;
    }
    Cut? Capture(Guid id,bool pickup)
    {
        try{return CaptureNative(id,pickup);}
        catch(Exception ex) when(ex is ArgumentException or InvalidOperationException or JsonException or IOException or OverflowException){return null;}
    }
    Cut? CaptureNative(Guid id,bool pickup)
    {
        var w=world;
        if(!Scope()||Logical() is not {} logical||journal.ReadBound(w) is not {} native||
           native.Orders.Where(x=>x.Offer.Order==id).Take(2).ToArray() is not [var row]||
           row.Consent==Guid.Empty||row.Offer.Lineage!=native.Lineage||row.Offer.Buyer!=native.Buyer||
           w.SystemOf<PopulationSystem>()?.Data is not {} pop||
           !Actor(row.Offer.Buyer,true,out var buyer,out var b,out var bc)||!Actor(row.Offer.Seller,false,out var seller,out var s,out var sc)||
           !Actor(row.Porter,false,out var porter,out var c,out var cc)||buyer==seller||buyer==porter||seller==porter||
           w.Squads.Find(sc.SquadId) is not {} shop||shop.Leader!=seller||shop.Faction!=sc.Faction||shop.Shop?.Building!=row.Offer.Counter||
           w.Squads.All.Count(x=>x.Shop?.Building==row.Offer.Counter)!=1||pop.FactionId(shop.Faction)!=row.Offer.Owner||
           w.Squads.Find(cc.SquadId) is not {} porterTeam||!porterTeam.Members.Contains(porter)||porterTeam.Faction!=shop.Faction||cc.Faction!=shop.Faction||
           w.Players.Of(shop.Faction) is not null||shop.Faction==w.Player.Faction||bc.Faction!=w.Player.Faction||
           w.Buildings.Find(row.OriginalDepot) is not {Complete:true,Destroyed:false} site||site.Owner!=shop.Faction||!Ready(site.Position)||
           w.Machines.Find(row.OriginalDepot) is not {Data.IsStorage:true,ShopStock:false,Storage:{} source} machine||
           pop.Items.Info(row.Offer.Record) is not {} itemInfo||!machine.Data.TakesByHand(row.Offer.Record,itemInfo.Type)||w.Machines.All.Count(x=>ReferenceEquals(x.Storage,source))!=1||
           bc.Inventory is not {} buyerBag||cc.Inventory is not {} porterBag||
           w.Squads.All.Any(x=>ReferenceEquals(x.Shop?.Stock,source)||x.Shop?.Containers.Any(k=>ReferenceEquals(w.Fixtures.Find(k)?.Contents,source))==true)||
           w.Fixtures.All.Any(f=>ReferenceEquals(f.Contents,source)))return null;
        int townIndex=shop.Shop.Terms.Site;
        if(pop.Sites.Where(t=>t.Index==townIndex).Take(2).ToArray() is not [var town]||string.IsNullOrEmpty(town.InstanceId)||
           pop.Sites.Count(t=>t.InstanceId==town.InstanceId)!=1||
           town.Buildings.Where(h=>h.Key==row.Offer.Counter||h.RuntimeKey==row.Offer.Counter).Take(2).ToArray() is not [var home]||
           !ReferenceEquals(shop.Ai?.OwnHome??shop.HomeBuilding,home)||pop.LevelOwnerOf(home,shop.Faction)!=shop.Faction||w.Fixtures.IsDestroyed(home))return null;
        var carrierPos=w.Characters.Next[c].Position;
        if(pickup?!Contact(carrierPos,site.Position,18):!Contact(carrierPos,w.Characters.Next[b].Position,22))return null;
        if(PhysicalEconomyReceiptChecks052.Read(source) is not {} sourceCut||PhysicalEconomyReceiptChecks052.Read(buyerBag) is not {} buyerCut||
           PhysicalEconomyReceiptChecks052.Read(porterBag) is not {} porterCut||!PhysicalEconomyReceiptChecks052.Distinct(sourceCut,buyerCut,porterCut))return null;
        return new(native,row,w.Tick,logical,town.InstanceId,new(site.Id,site.Record,row.Offer.Owner,site.TownSiteIndex),buyer,seller,porter,c,shop,porterTeam,
            w.Player.Money,shop.Money,porterTeam.Money,sourceCut,buyerCut,porterCut);
    }
    static bool Same(Cut a,Cut b)=>a.Tick==b.Tick&&a.Logical==b.Logical&&a.Town==b.Town&&a.Origin==b.Origin&&a.Buyer==b.Buyer&&a.Seller==b.Seller&&a.Porter==b.Porter&&
        ReferenceEquals(a.SellerAccount,b.SellerAccount)&&ReferenceEquals(a.PorterAccount,b.PorterAccount)&&ReferenceEquals(a.Source.Root,b.Source.Root)&&
        ReferenceEquals(a.BuyerBag.Root,b.BuyerBag.Root)&&ReferenceEquals(a.PorterBag.Root,b.PorterBag.Root);
    static bool SameCash(Cut a,Cut b)=>a.BuyerCash==b.BuyerCash&&a.SellerCash==b.SellerCash&&a.PorterCash==b.PorterCash;
    static bool Delta(PhysicalEconomyReceiptChecks052.GridCut a,PhysicalEconomyReceiptChecks052.GridCut b,PhysicalEconomyReceiptChecks052.Pattern p,int plain,int marked)=>
        PhysicalEconomyReceiptChecks052.Delta(a,b,p,plain,marked);
    // Called before an independently authorized, actual existing FencedBusinessTransactions.PickUp.
    // This return is diagnostic readiness only, never permission to invoke the transaction.
    internal bool BeginPickup(Guid id,ItemInstance quotedUnmarkedVariant)
    {
        if(bracket is not null||!Available(id)||pickups.ContainsKey(id)||Capture(id,true) is not {} a||a.Row.Phase!=BusinessCustodyEnvelope.Stage.Accepted||
           a.Row.Physical is not null||a.Logical<a.Row.AcceptedAt||a.Logical>=a.Row.PickupDeadline||
           PhysicalEconomyReceiptChecks052.PatternOf(a.Row.Offer,quotedUnmarkedVariant) is not {} pattern||
           PhysicalEconomyReceiptChecks052.PlainCount(a.Source,pattern)<a.Row.Offer.Units||NativeCustodyScan.OtherLive(world,PreparedNativeCarriedSettlement.CustodyNamespace,pattern.Tag))
            return Fail("no exact independently observed native pickup cut");
        bracket=new(id,pattern,a,true);LastRefusal=null;return true;
    }
    internal bool FinishPickup(Guid id)
    {
        if(bracket is not {Pickup:true} b||b.Order!=id)return Fail("no matching single pickup bracket");
        bracket=null;var a=b.Before;var p=b.Pattern;var n=a.Row.Offer.Units;
        if(Capture(id,true) is not {} z||!Same(a,z)||!SameCash(a,z)||
           !PhysicalEconomyReceiptChecks052.Transition(a.Journal,z.Journal,id,BusinessCustodyEnvelope.Stage.Accepted,BusinessCustodyEnvelope.Stage.InTransit,out var row)||
           row.Physical is not {} inTransit||inTransit.Origin!=a.Origin||inTransit.Original!=a.Row.Offer||inTransit.Carrier!=a.Row.Porter||inTransit.Tag!=p.Tag||inTransit.Tick!=a.Logical||
           !Delta(a.Source,z.Source,p,-n,0)||!Delta(a.PorterBag,z.PorterBag,p,0,n)||!Delta(a.BuyerBag,z.BuyerBag,p,0,0)||
           PhysicalEconomyReceiptChecks052.MarkedCount(a.PorterBag,p)!=0||PhysicalEconomyReceiptChecks052.MarkedCount(z.PorterBag,p)!=n||
           NativeCustodyScan.OtherLive(world,PreparedNativeCarriedSettlement.CustodyNamespace,p.Tag,z.PorterSlot))
        {refused.Add(id);return Fail("pickup transaction did not conserve observed stock, tagged cargo, purse and journal");}
        pickups.Add(id,new(p,z));LastRefusal=null;return true;
    }
    // Cold/new instances have no independently witnessed physical pickup. They cannot infer it from terminal or saved words.
    internal bool BeginDelivery(Guid id)
    {
        if(bracket is not null||!Available(id)||!pickups.TryGetValue(id,out var picked)||Capture(id,false) is not {} a||
           a.Row!=picked.After.Row||a.Row.Phase!=BusinessCustodyEnvelope.Stage.InTransit||a.Logical<picked.After.Logical||a.Tick<picked.After.Tick||
           a.Origin!=picked.After.Origin||a.Town!=picked.After.Town||a.Buyer!=picked.After.Buyer||a.Seller!=picked.After.Seller||a.Porter!=picked.After.Porter||
           !ReferenceEquals(a.Source.Root,picked.After.Source.Root)||!ReferenceEquals(a.BuyerBag.Root,picked.After.BuyerBag.Root)||!ReferenceEquals(a.PorterBag.Root,picked.After.PorterBag.Root)||
           !ReferenceEquals(a.SellerAccount,picked.After.SellerAccount)||!ReferenceEquals(a.PorterAccount,picked.After.PorterAccount)||
           PhysicalEconomyReceiptChecks052.MarkedCount(a.PorterBag,picked.Pattern)!=a.Row.Offer.Units||
           !PhysicalEconomyReceiptChecks052.SameClaim(picked.After.PorterBag,a.PorterBag,picked.Pattern)||
           NativeCustodyScan.OtherLive(world,PreparedNativeCarriedSettlement.CustodyNamespace,picked.Pattern.Tag,a.PorterSlot))
            return Fail("no matching same-world witnessed pickup and native delivery contact");
        bracket=new(id,picked.Pattern,a,false);LastRefusal=null;return true;
    }
    internal static string ReceiptKey(string lineage,Guid id)=>Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new{kind="LEB-physical-delivery-v1",lineage,id}))));
    // Emits a detached receipt for a future explicitly separate, deduplicating economy sink.
    // Never call TradeObservers.Report or mutate price pressure from this read-only witness.
    internal Receipt? FinishDelivery(Guid id)
    {
        if(bracket is not {Pickup:false} b||b.Order!=id||!pickups.ContainsKey(id)){Fail("no matching single delivery bracket");return null;}
        bracket=null;var a=b.Before;var p=b.Pattern;var offer=a.Row.Offer;int n=offer.Units;long total=n*offer.UnitPrice;
        Receipt? Refuse(){refused.Add(id);pickups.Remove(id);Fail("delivery did not independently conserve source, cargo, purse and paid native journal");return null;}
        if(Capture(id,false) is not {} z||!Same(a,z)||
           !PhysicalEconomyReceiptChecks052.Transition(a.Journal,z.Journal,id,BusinessCustodyEnvelope.Stage.InTransit,BusinessCustodyEnvelope.Stage.Paid,out var row)||
           row.Physical is not {Paid:{} paid} final||final.Origin!=a.Origin||final.Tick!=a.Logical||paid.Tick!=a.Logical||paid.Original!=offer||paid.Carrier!=a.Row.Porter||
           paid.BuyerBefore!=a.BuyerCash||paid.BuyerAfter!=z.BuyerCash||paid.SellerBefore!=a.SellerCash||paid.SellerAfter!=z.SellerCash||
           !PhysicalEconomyReceiptChecks052.Amounts(a.BuyerCash,z.BuyerCash,a.SellerCash,z.SellerCash,a.PorterCash,z.PorterCash,ReferenceEquals(a.SellerAccount,a.PorterAccount),total)||
           !Delta(a.Source,z.Source,p,0,0)||!Delta(a.PorterBag,z.PorterBag,p,0,-n)||!Delta(a.BuyerBag,z.BuyerBag,p,n,0)||
           PhysicalEconomyReceiptChecks052.MarkedCount(a.PorterBag,p)!=n||PhysicalEconomyReceiptChecks052.MarkedCount(z.PorterBag,p)!=0||
           NativeCustodyScan.OtherLive(world,PreparedNativeCarriedSettlement.CustodyNamespace,p.Tag))return Refuse();
        if(!completed.Add(id))return Refuse();pickups.Remove(id);LastRefusal=null;
        var receipt=new Receipt(ReceiptKey(offer.Lineage,id),offer.Lineage,id,z.Journal.Revision,z.Tick,z.Logical,z.Town,offer.Business,offer.Counter,offer.Owner,offer.Record,p.Plain,n,offer.UnitPrice,total,
            offer.Buyer,offer.Seller,row.Porter,z.Origin,a.BuyerCash,z.BuyerCash,a.SellerCash,z.SellerCash);
        if(!inbox.Publish(receipt.ReceiptId,receipt))return Refuse();
        return receipt;
    }
    // Future economy sink must consume this exact live ticket at its issuing serial cut.
    // No TradeObservers.Report, persistence or price mutation is performed here.
    internal bool IsIssuingWorld(World actual)=>ReferenceEquals(world,actual);
    internal bool TakeForIndependentEconomy(Receipt receipt)
    {
        if(!Scope()||receipt.NativeTick!=world.Tick||Logical()!=receipt.LogicalTick||!completed.Contains(receipt.Order)||
           receipt.ReceiptId!=ReceiptKey(receipt.Lineage,receipt.Order)||journal.ReadBound(world) is not {} saved||
           saved.Lineage!=receipt.Lineage||saved.Revision!=receipt.JournalRevision||
           saved.Orders.Where(x=>x.Offer.Order==receipt.Order).Take(2).ToArray() is not [{Phase:BusinessCustodyEnvelope.Stage.Paid,Physical:{Paid:{}}}]||
           !inbox.Consume(receipt.ReceiptId,receipt))return Fail("no exact unconsumed live native settlement ticket");
        LastRefusal=null;return true;
    }
}
#endif