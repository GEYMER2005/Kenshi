using System;
using System.Collections.Generic;
using TreasuryQA;

int count=0;
void Check(bool ok,string s){if(!ok)throw new Exception(s);count++;Console.WriteLine("PASS "+s);}
var e=new Treasury("world","town-enterprise","wallet",2,120,100,
    new[]{new Block("payroll",Encumbrance.DueDebt,10),new Block("city",Encumbrance.Restricted,15),new Block("order",Encumbrance.PendingHold,10)},
    new[]{"mill","goods"},true);
var used=new HashSet<Guid>();
Need Candidate(Priority rank,long cats,Evidence evidence=Evidence.Required){
    var id=Guid.NewGuid();var sku=rank.ToString();
    return new Need(id,rank,sku,1,160,evidence,new Ask(Guid.NewGuid(),e.World,id,"supplier","supplier-wallet",e.Payer,sku,1,cats,2,120,200,true));
}
Proposal Plan(Treasury t,params Need[] n)=>Budget.Plan(t,n,used);
var food=Candidate(Priority.Food,50); var band=Candidate(Priority.Bandages,20); var input=Candidate(Priority.InputAndStart,5);
var guard=Candidate(Priority.Guard,3);var ext=Candidate(Priority.Expansion,1);
var p=Plan(e,ext,food,guard,band,input);
Check(p.State==Decision.ExactOfferOnly&&p.Need==food.Id&&p.Spendable==65,"food outranks expansion");
Check(Plan(e,ext,band,input).Need==band.Id,"bandages before startup");
Check(Plan(e,ext,input,guard).Need==input.Id,"startup before guard");
Check(Plan(e,ext,guard).Need==guard.Id,"guard before expansion");
Check(Plan(e with {Cash=40},ext,food).State==Decision.Hold,"refuse easier low-priority purchase");
Check(Plan(e with {Cash=0},food).State==Decision.NeedsEarnedIncome,"empty cash signals only");
Check(Plan(e with {Cash=null},food).State==Decision.Hold,"unknown cash is not zero");
Check(Plan(e,food with {Urgency=Evidence.Unknown},ext).State==Decision.Hold,"unknown priority cannot be skipped");
Check(Plan(e,food with {Urgency=Evidence.NotRequired},ext).Need==ext.Id,"proved unnecessary priority can be skipped");
Check(Plan(e,food with {Offer=null},ext).State==Decision.Hold,"unknown exact price not zero");
Check(Plan(e,food with {Offer=food.Offer! with {ValidUntil=120}}).State==Decision.Hold,"expired offer");
Check(Plan(e,food with {Offer=food.Offer! with {SellerWallet=e.Payer}}).State==Decision.Hold,"same-wallet offer");
Check(Plan(e,food with {Offer=food.Offer! with {Units=2}}).State==Decision.Hold,"wrong exact quantity");
Check(Plan(e with {Blocks=new[]{new Block("same",Encumbrance.DueDebt,8),new Block("same",Encumbrance.PendingHold,8)}},food).State==Decision.Hold,"duplicated obligation refused");
Check(Plan(e,food,food).State==Decision.Hold,"duplicate need refused");
var q=p.Offer!;
var receipt=new Receipt(Guid.NewGuid(),q.Quote,e.World,e.Payer,q.Seller,q.SellerWallet,q.ExactVariant,q.Units,2,3,121,100,50,21,71,true);
Check(Budget.VerifyReceipt(e,p,receipt,used),"exact debit plus credit plus physical receipt");
Check(!Budget.VerifyReceipt(e,p,receipt with {SellerAfter=21},used),"cannot create or destroy money");
Check(!Budget.VerifyReceipt(e,p,receipt with {IndependentlyObservedPhysicalHandoff=false},used),"currency alone no handoff");
Check(!Budget.VerifyReceipt(e,p,receipt with {ResultRevision=2},used),"stale native result");
Check(!Budget.VerifyReceipt(e,p,receipt with {SellerWallet=e.Payer},used),"wallet alias");
Check(!Budget.VerifyReceipt(e,p,receipt with {PayerBefore=101,PayerAfter=51},used),"exact payer baseline");
used.Add(receipt.Id);
Check(!Budget.VerifyReceipt(e,p,receipt,used),"receipt replay refused");
used.Add(q.Quote);
Check(Plan(e,food).State==Decision.Hold,"quote replay refused");
var bankruptcy=Budget.SignalInsolvency(e,true);
Check(bankruptcy is {Insolvent:true}&&ReferenceEquals(bankruptcy.Observation,e)&&e.Blocks.Count==3&&e.Assets.Count==2&&e.Cash==100,"bankruptcy preserves observed assets debts and cash");
Check(Budget.SignalInsolvency(e,false) is null,"no forced closure on unknown evidence");
Console.WriteLine($"PASS {count} structural treasury checks; no game, payment, mining or authority.");
