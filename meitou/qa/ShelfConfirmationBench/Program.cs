using System;
using System.Linq;
using LivingEconomyBridge.ConnectedOrder;
var world=new object();
var basis=new Basis(world,1,11,22,"depot","variant","token",8,3,2,1000,200,90);
var g=new ShelfConfirmationBench<Basis>((a,b)=>a==b&&ReferenceEquals(a.World,b.World));
int n=0;
long tick=100;
void Check(bool ok,string why){if(!ok)throw new Exception(why);n++;}
ShelfConfirmationBench<Basis>.Prompt Open(){
   tick+=10;var selection=new PassiveQuantityIntent<Basis>();
   selection.Observe(basis,tick-3);
   var row=selection.Visible(basis)??throw new Exception("button");
   Check(selection.Pick(row.Nonce),"exact pick for quantity modal");
   selection.Observe(basis,tick-2);
   var quantityModal=selection.TakeOpen(basis)??throw new Exception("qty modal");
   Check(selection.Reply(quantityModal,5),"quantity=5");
   Check(selection.Observe(basis,tick-1)==5,"serial exact quantity");
   var choice=selection.TakeCompleted(basis,tick)??throw new Exception("choice");
   Check(g.Offer(choice.Selected.Nonce,basis,world,choice.VerifiedTick,tick,choice.Deadline),"typed confirmation offer");
   return g.Present(basis)??throw new Exception("native confirm modal");
}
void Drift(Basis changed,string why){
   var p=Open();Check(g.Reply(p,true),why+" setup");
   Check(g.Observe(changed,tick+1) is null&&g.Observe(basis,tick+1) is null,why);
}
Check(g.Present(basis) is null&&g.Observe(basis,tick) is null,"no unsolicited confirmation");
Check(!g.Offer(Guid.NewGuid(),basis,world,tick-2,tick,tick+20),"selection stale before presentation");
var positive=Open();
Check(g.Present(basis) is null&&!g.Reply(positive with {},true),"one modal and instance-bound reply");
Check(g.Reply(positive,true)&&!g.Reply(positive,false),"first reply only");
var yes=g.Observe(basis,tick+1);
Check(yes is {Yes:true}&&yes.Prompt.Basis.Price==90&&ReferenceEquals(yes.Prompt,positive),"exact typed yes no effects");
Check(g.Observe(basis,tick+1) is null&&!g.Reply(positive,true),"no repeated receipt");
Check(!g.Offer(positive.Selection,basis,world,tick-1,tick+1,tick+20),"no old picker-origin replay");
var negative=Open();Check(g.Reply(negative,false)&&g.Observe(basis,tick+1) is {Yes:false},"native No or dismiss");
var close=Open();g.Clear();Check(!g.Reply(close,true)&&g.Observe(basis,tick+1) is null,"native close");
var expired=Open();Check(g.Reply(expired,true)&&g.Observe(basis,expired.Expires) is null,"expires even if stale yes arrives");
Drift(basis with {Epoch=2},"reopen same stable actors");
Drift(basis with {World=new object()},"world change");
Drift(basis with {Buyer=99},"wrong buyer");
Drift(basis with {Seller=99},"wrong seller");
Drift(basis with {Revision=9},"stock frame changed");
Drift(basis with {Variant="altered"},"exact variant changed");
Drift(basis with {Token="different"},"recycled token");
Drift(basis with {Shelf=2},"physical shelf depletion");
Drift(basis with {DepotCount=1},"physical depot depletion");
Drift(basis with {Depot="foreign"},"unauthorized source");
Drift(basis with {BuyerCats=999},"buyer wallet drift");
Drift(basis with {SellerCats=201},"seller wallet drift");
Drift(basis with {Price=91},"quote drift");
var race=Open();Check(Enumerable.Range(0,20).AsParallel().Count(_=>g.Reply(race,true))==1,"one native reply");
Check(Enumerable.Range(0,20).AsParallel().Count(_=>g.Observe(basis,tick+1) is {Yes:true})==1,"one typed acknowledgement");
Console.WriteLine($"SHELF_CONFIRMATION_BENCH_CHECKS pass=True assertions={n} game=False purchase=False");
sealed record Basis(object World,long Epoch,ulong Buyer,ulong Seller,string Depot,string Variant,string Token,
    long Revision,int Shelf,int DepotCount,long BuyerCats,long SellerCats,long Price);
