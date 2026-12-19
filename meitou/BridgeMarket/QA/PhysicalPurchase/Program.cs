using System;
using System.Linq;
using System.Numerics;
using LivingEconomyBridge.Market;
using LivingEconomyBridge.Meitou;
using Meitou.Simulation.Items;
static void Require(bool p, string why){if(!p)throw new InvalidOperationException(why);}
static ItemInstance Lot(string id,int amount,int limit=10)=>new(){Record=id,Quantity=amount,Width=1,Height=1,StackLimit=limit};
static long Units(Inventory i,string id)=>i.Items.Where(x=>x.Record==id).Sum(x=>(long)x.Quantity);
void Transfer(int units,int limit,int existing,int expected)
{
    Inventory from=new(1,1),into=new(1,1);
    var lot=Lot("water",units,limit);
    from.Items.Add(lot);
    if(existing>0)into.Items.Add(Lot("water",existing,limit));
    int actual=InventoryTransfer.TryMoveUpTo(from,lot,into,units);
    Require(actual==expected && Units(from,"water")==units-expected && Units(into,"water")==expected+existing,$"physical conservation result={actual} expected={expected}");
}
Transfer(3,10,1,3);Transfer(3,3,2,1);Transfer(3,3,3,0);
{
    Inventory from=new(1,1),into=new(1,1);
    var lot=Lot("water",3,3);from.Items.Add(lot);into.Items.Add(Lot("other",1,1));
    Require(!InventoryTransfer.TryMove(from,lot,into,3) && Units(from,"water")==3 && Units(into,"water")==0,"full target effects");
    Require(!InventoryTransfer.TryMove(from,lot,from,1) && Units(from,"water")==3,"alias effects");
    Require(!InventoryTransfer.TryMove(from,lot.Copy(),into,1) && Units(from,"water")==3,"lot identity");
}
var rand=new Random(36120);
for(int test=0;test<100000;test++)
{
    int n=test%3==0?rand.Next(-4,20):rand.Next(-5,int.MaxValue);
    long price=test%3==0?rand.Next(0,30):rand.NextInt64(0,long.MaxValue);
    long b=test%7==0?rand.NextInt64(-200,200):rand.NextInt64(0,long.MaxValue);
    long s=test%5==0?rand.NextInt64(-200,200):rand.NextInt64(0,long.MaxValue);
    BigInteger exact=new BigInteger(n)*price;
    bool want=n>0&&price>0&&b>=0&&s>=0&&exact<=b&&s+exact<=long.MaxValue;
    bool got=PurchaseArithmetic.TryPrice(n,price,b,s,out long cost);
    Require(got==want && (!got?cost==0:new BigInteger(cost)==exact),"money exactness or overflow");
}
Console.WriteLine("PASS 100000 price cases; 6 native inventory full/partial/refusal and identity cases");