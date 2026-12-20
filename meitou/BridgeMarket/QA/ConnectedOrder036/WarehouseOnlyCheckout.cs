using System;
using System.Linq;
using Meitou.Simulation;

namespace LivingEconomyBridge.ConnectedOrder;

/// Single-seat acknowledgement for a warehouse-only purchase. No native stock
/// purchase and no debit before the existing verified physical handoff.
internal sealed class WarehouseOnlyCheckout
{
   internal sealed record Prompt(Guid PromptId,WarehouseOnlyQuote.Offer Quote);
   sealed record Pending(World World,Prompt Prompt,ManagedBusinessStock.Authority Scope,string Warehouse,string Vault);
   Pending? pending;

   static ManagedBusinessStock.Authority Freeze(ManagedBusinessStock.Authority scope)=>
      scope with {WarehouseSites=scope.WarehouseSites.ToArray(),EscrowSites=scope.EscrowSites.ToArray()};
   static bool Same(ManagedBusinessStock.Authority a,ManagedBusinessStock.Authority b)=>
      a.Business==b.Business&&a.CounterKey==b.CounterKey&&a.OwnerRecord==b.OwnerRecord&&
      a.WarehouseSites.Order(StringComparer.Ordinal).SequenceEqual(b.WarehouseSites.Order(StringComparer.Ordinal),StringComparer.Ordinal)&&
      a.EscrowSites.Order(StringComparer.Ordinal).SequenceEqual(b.EscrowSites.Order(StringComparer.Ordinal),StringComparer.Ordinal);
   internal Prompt? Present(World w,WarehouseOnlyQuote.Offer quote,long epoch,ManagedBusinessStock.Authority scope,
                         string warehouse,string vault,ManagedEscrow protection,bool permitBaseNativePricing)
   {
      if(pending is not null||warehouse==vault||!scope.WarehouseSites.Contains(warehouse,StringComparer.Ordinal)||
         !scope.EscrowSites.Contains(vault,StringComparer.Ordinal)||!protection.StillProtected(w,vault)||
         !WarehouseOnlyQuote.StillAuthorized(w,scope,quote,epoch,permitBaseNativePricing)||w.Player.Money<quote.Total)return null;
      var p=new Prompt(Guid.NewGuid(),quote with {Variant=quote.Variant.Copy()});
      pending=new(w,p,Freeze(scope),warehouse,vault);return p with {Quote=p.Quote with {Variant=p.Quote.Variant.Copy()}};
   }
   internal PhysicalReservation.Lease? Answer(World w,Guid prompt,long epoch,bool yes,ManagedBusinessStock.Authority live,
         ManagedEscrow protection,PhysicalReservation reservations,bool permitBaseNativePricing)
   {
      if(pending is not {} p||!ReferenceEquals(w,p.World)||p.Prompt.PromptId!=prompt)return null;
      pending=null;
      if(!yes||!Same(live,p.Scope)||w.Player.Money<p.Prompt.Quote.Total||
         !WarehouseOnlyQuote.StillAuthorized(w,live,p.Prompt.Quote,epoch,permitBaseNativePricing))return null;
      return reservations.ReserveWarehouseOnly(w,p.Prompt.Quote,live,protection,p.Warehouse,p.Vault);
   }
   internal void Close() => pending=null;
}
