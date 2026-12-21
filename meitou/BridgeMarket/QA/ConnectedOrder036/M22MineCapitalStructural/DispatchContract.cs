using System;
using System.Collections.Generic;
using System.Linq;

internal enum Mode { IndependentLocal, Centralized }
internal enum DestinationRole { HungryMine, Capital }
internal enum ClaimStage { Reserved, AllocatedOnce, Returned, Refused, Intercepted, Delivered, Frozen }
internal sealed record Policy(Mode Mode,string LocalDistrict,string CentralHub);
internal sealed record Demand(string Id,string Destination,string District,DestinationRole Role,string Variant,int Unmet,long Revision,bool Attested,bool SelfSupplyFailed);
internal sealed record Surplus(string Origin,string District,string Variant,string Lot,int PhysicalTotal,int Retain,int OtherCommitted,int ExactLotQty,long Revision,bool Attested,bool OriginApproved);
internal sealed record Claim(string Id,Demand Need,Policy Policy,Surplus Stock,int Qty,ClaimStage Stage);
internal sealed record AllocationObservation(string ClaimId,string Origin,string Lot,string Variant,int Quantity,long BeforeRevision,long AfterRevision,
    int SourceBefore,int SourceAfter,string Holder,int HolderBefore,int HolderAfter,bool ExactObserved);
internal sealed record Outcome(string ClaimId,string Lot,string Variant,string Origin,string Destination,int Quantity,ClaimStage Stage,
    long Revision,bool ExactObserved,bool SourceUnchanged,bool SameLotAtOrigin);
internal sealed class DispatchContract
{
 readonly object gate=new();
 readonly Dictionary<string,Claim> claims=new(StringComparer.Ordinal);
 readonly HashSet<string> terminalLotKeys=new(StringComparer.Ordinal);
 readonly HashSet<string> attemptedOrigins=new(StringComparer.Ordinal);
 readonly HashSet<string> deliveryDemand=new(StringComparer.Ordinal);
 readonly HashSet<string> frozenOrigins=new(StringComparer.Ordinal);
 readonly Dictionary<string,long> originRevision=new(StringComparer.Ordinal);
 readonly Dictionary<string,long> demandRevision=new(StringComparer.Ordinal);
 static string StockKey(Surplus s)=>s.Origin+"|"+s.Variant;
 static string Attempt(Demand d,Surplus s)=>d.Id+"|"+d.Destination+"|"+d.Variant+"|"+s.Origin;
 static string DemandKey(Demand d)=>d.Id+"|"+d.Destination+"|"+d.Variant;
 static bool Key(string k)=>!string.IsNullOrWhiteSpace(k)&&!k.Contains('|');
 static bool RoleAllows(Policy p,Demand d,Surplus s)=>p.Mode switch{
   Mode.IndependentLocal=>p.LocalDistrict==d.District&&s.District==d.District,
   Mode.Centralized=>p.CentralHub==s.Origin,
   _=>false
 };
 static bool Closed(ClaimStage s)=>s is not (ClaimStage.Reserved or ClaimStage.AllocatedOnce);
 public Claim? Get(string id){lock(gate)return claims.GetValueOrDefault(id);}
 // A reservation is an in-memory exclusion only; it is never a move, grant, payment or debit.
 public bool Reserve(string id,Policy policy,Demand need,Surplus stock,int qty){lock(gate)return ReserveLocked(id,policy,need,stock,qty);}
 bool ReserveLocked(string id,Policy policy,Demand need,Surplus stock,int qty){
   if(!Key(id)||!Key(need.Id)||!Key(need.Destination)||!Key(need.District)||!Key(need.Variant)||!Key(stock.Origin)||!Key(stock.District)||!Key(stock.Lot)||
      !Enum.IsDefined(need.Role)||!need.Attested||!need.SelfSupplyFailed||!stock.Attested||!stock.OriginApproved||
      !RoleAllows(policy,need,stock)||need.Destination==stock.Origin||need.Variant!=stock.Variant||qty<=0||qty!=stock.ExactLotQty||
      need.Unmet<qty||stock.PhysicalTotal<0||stock.Retain<0||stock.OtherCommitted<0||stock.Revision<0||need.Revision<0||
      claims.ContainsKey(id)||terminalLotKeys.Contains(stock.Lot)||attemptedOrigins.Contains(Attempt(need,stock))||
      deliveryDemand.Contains(DemandKey(need))||frozenOrigins.Contains(StockKey(stock))||
      originRevision.TryGetValue(StockKey(stock),out var rev)&&stock.Revision<rev||
      demandRevision.TryGetValue(DemandKey(need),out var nr)&&need.Revision<=nr||
      claims.Values.Any(c=>!Closed(c.Stage)&&(DemandKey(c.Need)==DemandKey(need)||c.Stock.Lot==stock.Lot)))return false;
   var held=claims.Values.Where(c=>c.Stage==ClaimStage.Reserved&&StockKey(c.Stock)==StockKey(stock)).Sum(c=>(long)c.Qty);
   if((long)stock.PhysicalTotal-stock.Retain-stock.OtherCommitted-held<qty)return false;
   originRevision[StockKey(stock)]=stock.Revision;
   demandRevision[DemandKey(need)]=need.Revision;
   claims.Add(id,new(id,need,policy,stock,qty,ClaimStage.Reserved));return true;
 }
 // Only acknowledges a transfer already witnessed by an independent future adapter.
 // The contender's starting snapshot, both physical deltas and exact identity must still match.
 public bool ObserveAllocation(AllocationObservation e){lock(gate)return AllocateLocked(e);}
 bool AllocateLocked(AllocationObservation e){
   if(!claims.TryGetValue(e.ClaimId,out var c)||c.Stage!=ClaimStage.Reserved)return false;
   if(!e.ExactObserved||e.Origin!=c.Stock.Origin||e.Lot!=c.Stock.Lot||e.Variant!=c.Stock.Variant||e.Quantity!=c.Qty||
      e.BeforeRevision!=c.Stock.Revision||e.BeforeRevision!=originRevision[StockKey(c.Stock)]||e.AfterRevision<=e.BeforeRevision||
      e.SourceBefore!=c.Stock.PhysicalTotal||e.SourceAfter<0||(long)e.SourceBefore-e.SourceAfter!=c.Qty||
      !Key(e.Holder)||e.Holder==e.Origin||e.HolderBefore!=0||e.HolderAfter!=c.Qty){Freeze(c);return false;}
   originRevision[StockKey(c.Stock)]=e.AfterRevision;
   terminalLotKeys.Add(c.Stock.Lot);
   claims[c.Id]=c with {Stage=ClaimStage.AllocatedOnce};return true;
 }
 public bool ObserveOutcome(Outcome e){lock(gate)return ConcludeLocked(e);}
 bool ConcludeLocked(Outcome e){
   if(!claims.TryGetValue(e.ClaimId,out var c)||Closed(c.Stage))return false;
   if(!e.ExactObserved||e.Lot!=c.Stock.Lot||e.Variant!=c.Stock.Variant||e.Origin!=c.Stock.Origin||e.Destination!=c.Need.Destination||
      e.Quantity!=c.Qty||e.Revision<originRevision[StockKey(c.Stock)]){Freeze(c);return false;}
   bool valid=e.Stage switch{
     ClaimStage.Refused=>c.Stage==ClaimStage.Reserved&&e.SourceUnchanged&&e.SameLotAtOrigin,
     ClaimStage.Intercepted=>c.Stage==ClaimStage.AllocatedOnce&&!e.SameLotAtOrigin,
     ClaimStage.Returned=>c.Stage==ClaimStage.AllocatedOnce&&e.SameLotAtOrigin&&e.Revision>originRevision[StockKey(c.Stock)],
     ClaimStage.Delivered=>c.Stage==ClaimStage.AllocatedOnce&&!e.SameLotAtOrigin,
     _=>false
   };
   if(!valid){Freeze(c);return false;}
   originRevision[StockKey(c.Stock)]=e.Revision;
   attemptedOrigins.Add(Attempt(c.Need,c.Stock));
   terminalLotKeys.Add(c.Stock.Lot);
   if(e.Stage==ClaimStage.Delivered)deliveryDemand.Add(DemandKey(c.Need));
   claims[c.Id]=c with {Stage=e.Stage};return true;
 }
 void Freeze(Claim c){
   claims[c.Id]=c with {Stage=ClaimStage.Frozen};
   attemptedOrigins.Add(Attempt(c.Need,c.Stock));terminalLotKeys.Add(c.Stock.Lot);
   frozenOrigins.Add(StockKey(c.Stock));
   // Ambiguity is NOT a switch trigger for the same demand.
   deliveryDemand.Add(DemandKey(c.Need));
 }
}
