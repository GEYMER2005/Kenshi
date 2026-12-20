using System;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text.Json;
using Meitou.Data.World;
using Meitou.Simulation;
using Meitou.Simulation.Items;
using Meitou.Simulation.Population;

namespace LivingEconomyBridge.ConnectedOrder;

/// Opt-in integration primitive. This class is not registered from Mod.Initialize.
/// Caller must establish expiry/authorization and persist returned terminal state
/// in the same native save boundary, and must not derive expected offer from untrusted saved bytes.
internal sealed class PreparedNativeCarriedSettlement
{
    internal sealed record Authority(string ExactSaveFolder,string Lineage,string Business,string Counter,string Owner,
                                      System.Collections.Generic.IReadOnlyList<string>? Warehouses=null);
    internal sealed record Resolution(NativeDeliverySettlement.Outcome Outcome,CarriedCheckoutEnvelope.Snapshot? Final,
                                      NativeDeliverySettlement.Paid? ObservedNative=null,bool MustReconcile=false);
    internal const string CustodyNamespace="connected-order-custody";
    readonly NativeDeliverySettlement native=new();
    static bool Key(string s)=>!string.IsNullOrWhiteSpace(s)&&s==s.Trim();
    static bool ScopeMatches(World w,Authority a,CarriedCheckoutEnvelope.Offer o)=>
        w.Settings.Server is null&&w.Players.Seats.Count==1&&Key(a.ExactSaveFolder)&&
        Path.IsPathFullyQualified(a.ExactSaveFolder)&&
        string.Equals(w.Start.SaveFolder,a.ExactSaveFolder,OperatingSystem.IsWindows()?StringComparison.OrdinalIgnoreCase:StringComparison.Ordinal)&&
        a.Lineage==o.Lineage&&a.Business==o.Business&&a.Counter==o.Counter&&a.Owner==o.Owner;
    // Computes exact live identity, not a match by item display name, quantity, or base record alone.
    internal static string? Variant(ItemInstance v)=>!PlainGoodsIdentity.Eligible(v)?null:
        JsonSerializer.Serialize(new{v.Record,v.Type,v.MaterialId,v.CompanyId,v.ColourId,v.Tags,v.Mark,v.Level,
           v.Quality,v.Crafter,v.CrafterClan,v.CrafterPlayers,v.Uniform,v.ItemFunction,v.Charges,v.MaxCharges,
           v.LimbDamage,v.LimbWear,v.LimbStun,v.Rotated,v.Width,v.Height,v.StackLimit});
    static long Marks(Inventory g,string mark)=>g.All().Where(x=>x.TagOf(CustodyNamespace)==mark).Sum(x=>(long)x.Quantity);
    static NativeDeliverySettlement.Terms Terms(CarriedCheckoutEnvelope.Snapshot x)=>new(x.Original.Order,x.Original.Counter,
        x.Original.Owner,x.Original.Record,CustodyNamespace,x.Tag,x.Original.Seller,
        x.Original.Buyer,x.Carrier,x.Original.Units,x.Original.UnitPrice);
    // runtimeTick is process-local; logicalTick is a caller-attested monotone
    // save clock on this lineage, never a process-local tick from a reloaded client.
    internal bool RememberClosed(World w,Authority a,CarriedCheckoutEnvelope.Offer independentlyExpected,ReadOnlyMemory<byte> body,long logicalTick){
       var x=CarriedCheckoutEnvelope.Decode(body,independentlyExpected);
       if(x is not {Status:CarriedCheckoutEnvelope.Stage.Paid,Paid:{} r}||
          !ScopeMatches(w,a,independentlyExpected)||logicalTick<x.Tick)return false;
       return native.Remember(new(Terms(x),r.Tick,r.BuyerBefore,r.BuyerAfter,r.SellerBefore,r.SellerAfter));
    }
    internal Resolution Preview(World w,Authority a,CarriedCheckoutEnvelope.Offer expected,ReadOnlyMemory<byte> exactPendingBody,long logicalTick,bool authorized) => Check(w,a,expected,exactPendingBody,logicalTick,authorized,false);
    internal Resolution TryDeliver(World w,Authority a,CarriedCheckoutEnvelope.Offer expected,ReadOnlyMemory<byte> exactPendingBody,long logicalTick,bool authorized) => Check(w,a,expected,exactPendingBody,logicalTick,authorized,true);
    Resolution Check(World w,Authority a,CarriedCheckoutEnvelope.Offer independentlyExpected,
                                   ReadOnlyMemory<byte> exactPendingBody,long logicalTick,
                                   bool physicalWithdrawalAndPriorSourceWitnessConfirmed,bool commit)
    {
       Resolution Refuse()=>new(NativeDeliverySettlement.Outcome.Refused,null);
       if(!physicalWithdrawalAndPriorSourceWitnessConfirmed)return Refuse();
       var x=CarriedCheckoutEnvelope.Decode(exactPendingBody,independentlyExpected);
       if(x is not {Status:CarriedCheckoutEnvelope.Stage.InTransit}||x.Revision==long.MaxValue||
          logicalTick<x.Tick||!ScopeMatches(w,a,independentlyExpected)||w.Players.Seats[0].Held is not null||
          w.SystemOf<PopulationSystem>()?.Data is not {} p||w.ActiveZones is not {} active)return Refuse();
       var o=x.Original;
       var buyer=w.LastingIds.Find(new(o.Buyer));var seller=w.LastingIds.Find(new(o.Seller));var porter=w.LastingIds.Find(new(x.Carrier));
       if(buyer.IsNone||seller.IsNone||porter.IsNone||
          !w.Characters.TryResolveNext(buyer,out var b)||!w.Characters.TryResolveNext(porter,out var c)||
          !w.Characters.TryResolveNext(seller,out var s)||
          w.Characters.Cold(b) is not {IsPlayer:true,Inventory:{}} buyerState||buyerState.LastingId.Value!=o.Buyer||
          w.Characters.Cold(c) is not {IsPlayer:false,Inventory:{} bag} porterState||porterState.LastingId.Value!=x.Carrier||
          w.Characters.Cold(s) is not {IsPlayer:false,Inventory:{}} sellerState||sellerState.LastingId.Value!=o.Seller||
          p.FactionId(porterState.Faction)!=o.Owner||porterState.Faction!=sellerState.Faction)return Refuse();
       var shop=w.Squads.All.Where(g=>g.Shop?.Building==o.Counter).Take(2).ToArray();
       if(shop.Length!=1||shop[0].Leader!=seller||shop[0].Faction!=sellerState.Faction)return Refuse();
       Vector3 from=w.Characters.Next[c].Position,to=w.Characters.Next[b].Position;
       if(Vector3.DistanceSquared(from,to)>55*55||MathF.Abs(from.Y-to.Y)>22||
          !active.Contains(WorldLayout.ZoneOf(from.X,from.Z))||!active.Contains(WorldLayout.ZoneOf(to.X,to.Z))||
          !string.Equals(w.Walkability.InteriorNear(from,8),w.Walkability.InteriorNear(to,8),StringComparison.Ordinal))
            return new(NativeDeliverySettlement.Outcome.AwaitingContact,null);
       var items=bag.All().Where(i=>i.TagOf(CustodyNamespace)==x.Tag).ToArray();
       if(items.Sum(i=>(long)i.Quantity)!=o.Units||items.Any(i=>i.Record!=o.Record||Variant(i)!=o.Variant))return Refuse();
       // Scan globally only when about to settle, not during every movement tick.
       if(NativeCustodyScan.OtherLive(w,CustodyNamespace,x.Tag,c))return Refuse();
       // Ensure a structurally valid terminal body now, before native inventory or purses can change.
       long cost=o.Units*o.UnitPrice;
       if(w.Player.Money<cost||shop[0].Money<0||shop[0].Money>long.MaxValue-cost)
            return new(NativeDeliverySettlement.Outcome.NoFunds,null);
       var expected=new CarriedCheckoutEnvelope.NativePayment(o,x.Carrier,logicalTick,w.Player.Money,
           w.Player.Money-cost,shop[0].Money,shop[0].Money+cost);
       var terminal=CarriedCheckoutEnvelope.Close(x,expected,logicalTick);
       if(terminal is null||CarriedCheckoutEnvelope.Encode(terminal) is null)return Refuse();
       if(!commit){var prepared=native.Preview(w,Terms(x));return new(prepared,prepared==NativeDeliverySettlement.Outcome.Prepared?terminal:null);}
       var outcome=native.Deliver(w,Terms(x),out var actual);
       if(outcome!=NativeDeliverySettlement.Outcome.Paid||actual is null)return new(outcome,null);
       if(actual.Sale!=Terms(x)||actual.BuyerBefore!=expected.BuyerBefore||actual.BuyerAfter!=expected.BuyerAfter||
          actual.SellerBefore!=expected.SellerBefore||actual.SellerAfter!=expected.SellerAfter)
           return new(outcome,null,actual,MustReconcile:true);
       return new(outcome,terminal,actual);
    }
}
