using System;
using System.Linq;
using P=LivingEconomyBridge.ConnectedOrder.ProcurementBillPlan;
P.NativeBid Bid(string lot,string record,int units,long total,float distance=1)=>new(Guid.NewGuid(),"shop",lot,record,"exact",units,total,distance,200,true,true);
P.Need a=new("Alloy",4,1,1,true);P.Need b=new("Wires",2,0,0,true);P.Need c=new("Steel",2,1,0,true);
var all=new[]{Bid("a","Alloy",4,8),Bid("b","Wires",2,5),Bid("c","Steel",1,3)};
int passes=0;
void Check(bool v,string n){if(!v)throw new InvalidOperationException(n);passes++;Console.WriteLine("CLOUD_PROCURE_BILL_CASE "+n);}
var chosen=P.Plan([a,b,c],all,100,16);
Check(chosen is {Status:P.Result.Ready,Plan:{TotalCats:16,Bids.Count:3}},"exact complete multitype bill");
Check(P.Plan([a,b,c],all,100,15).Status==P.Result.OverBudget,"whole bill beyond budget");
Check(P.Plan([a,b with{CountConfirmed=false},c],all,100,100).Status==P.Result.UnknownDestination,"unknown not zero");
Check(P.Plan([a,b,c],all,200,100).Status==P.Result.CannotFill,"expired bid");
Check(P.Plan([a,b,c],all.Append(all[0] with{Quote=Guid.NewGuid()}).ToArray(),100,100).Status==P.Result.CannotFill,"same native lot twice");
Check(P.Plan([a,b,c],all.Append(Bid("other","Alloy",4,1) with {Quote=all[0].Quote}).ToArray(),100,100).Status==P.Result.CannotFill,"same token alias");
Check(P.Plan([a,b,c],all.Select(x=>x.Record=="Steel"?x with{Units=2}:x).ToArray(),100,100).Status==P.Result.CannotFill,"never split native quote");
Check(P.Plan([a,b,c],all.Select(x=>x.Record=="Steel"?x with{AuthorizedSeller=false}:x).ToArray(),100,100).Status==P.Result.CannotFill,"wrong authority doesn't fill");
Check(P.Plan([a with{PhysicallyAvailable=5},b with{PhysicallyAvailable=2},c with{PhysicallyAvailable=2}],[],100,0).Status==P.Result.CompleteAlready,"no purchases when real bill already covered");
Check(P.Plan([a,a],all,100,100).Status==P.Result.Invalid,"ambiguous duplicate demand input");
Check(P.Plan([a,b,c],all.Select(x=>x.Record=="Alloy"?x with{NativeSourceWitnessed=false}:x).ToArray(),100,100).Status==P.Result.CannotFill,"not a real source");
var priceTradeoff=new[]{Bid("large","Alloy",4,90),Bid("smallA","Alloy",2,3),Bid("smallB","Alloy",2,3)};
var cheap=P.Plan([new("Alloy",4,0,0,true)],priceTradeoff,100,6);
Check(cheap is {Status:P.Result.Ready,Plan:{TotalCats:6,Bids.Count:2}},"whole-bill price beats a larger expensive native bid");
Check(P.Plan([new("Alloy",4,0,0,true)],[Bid("one-lot","Alloy",2,3)],100,100).Status==P.Result.CannotFill,
   "one physical quotation may not be reused to fill missing units");
var tie=priceTradeoff.Append(Bid("exact","Alloy",4,6)).ToArray();
Check(P.Plan([new("Alloy",4,0,0,true)],tie,100,6) is {Status:P.Result.Ready,Plan:{Bids.Count:1}},"prefer fewer exact bids at same price");
var random=new Random(193263);
for(int trial=0;trial<250;trial++){
   int need=random.Next(1,13);
   var offers=Enumerable.Range(0,random.Next(1,11))
       .Select(i=>Bid("slot-"+i,"Trial",random.Next(1,6),random.Next(1,30),random.Next(0,3))).ToArray();
   int bestCount=int.MaxValue;long minCats=long.MaxValue;
   for(int mask=0;mask<(1<<offers.Length);mask++){
      int units=0, count=0;long sum=0;
      for(int idx=0;idx<offers.Length;idx++){
         if((mask&(1<<idx))==0)continue;
         units+=offers[idx].Units;sum+=offers[idx].TotalCats;count++;
      }
      if(units==need&&(sum<minCats||sum==minCats&&count<bestCount)){minCats=sum;bestCount=count;}
   }
   var bill=new[]{new P.Need("Trial",need,0,0,true)};
   var result=P.Plan(bill,offers,100,long.MaxValue);
   var reversed=P.Plan(bill,offers.Reverse().ToArray(),100,long.MaxValue);
   if(bestCount==int.MaxValue){
      if(result.Status!=P.Result.CannotFill||reversed.Status!=P.Result.CannotFill)
         throw new InvalidOperationException("nonexistent exact bill "+trial);
   }else if(result is not {Status:P.Result.Ready,Plan:{} plan}||reversed.Plan is not {} reversePlan
      ||plan.TotalCats!=minCats||plan.Bids.Count!=bestCount||plan.Bids.Sum(x=>x.Units)!=need
      ||plan.Bids.Select(x=>x.Quote).Distinct().Count()!=bestCount
      ||!plan.Bids.Select(x=>x.Quote).SequenceEqual(reversePlan.Bids.Select(x=>x.Quote)))
      throw new InvalidOperationException("minimum cost/quote ordering mismatch "+trial);
}
Check(true,"250 deterministic exhaustive-set oracles");
Console.WriteLine($"CLOUD_PROCURE_BILL_END pass=True cases={passes} structuralOnly=True");

