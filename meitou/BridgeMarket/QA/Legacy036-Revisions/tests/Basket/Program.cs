using System;
using System.Linq;
using LivingEconomyBridge.Meitou;
using Meitou.Simulation.Items;
const string water="1914-gamedata.base";
static ItemInstance Lot(string id,int amount,int limit=10)=>new(){Record=id,Quantity=amount,Width=1,Height=1,StackLimit=limit};
static void C(bool good,string message){if(!good)throw new Exception(message);}
static long Total(Inventory inv)=>inv.Items.Sum(i=>(long)i.Quantity);
Inventory A=new(2,1),B=new(2,1),cargo=new(2,1);
var x=Lot(water,2);var y=Lot(water,1);A.Items.Add(x);B.Items.Add(y);
(Inventory Grid,ItemInstance Lot,long Price)[] stock=[(A,x,22),(B,y,22)];
long buyer=200,seller=100;
C(PhysicalBasket036.TryBuy(stock,cargo,3,21,false,ref buyer,ref seller)==LocalPurchaseResult.QuoteChanged &&
   buyer==200 && seller==100 && Total(A)==2 && Total(B)==1 && Total(cargo)==0,"quote changed");
Inventory full=new(1,1);full.Items.Add(Lot("other",1,1));
C(PhysicalBasket036.TryBuy(stock,full,3,22,false,ref buyer,ref seller)==LocalPurchaseResult.SettlementRejected &&
   buyer==200 && seller==100 && Total(A)==2 && Total(B)==1 && Total(full)==1,"full capacity no sale");
long almost=long.MaxValue-10;
C(PhysicalBasket036.TryBuy(stock,cargo,3,22,false,ref buyer,ref almost)==LocalPurchaseResult.InsufficientFunds &&
   buyer==200 && almost==long.MaxValue-10 && Total(A)==2 && Total(B)==1,"seller overflow");
C(PhysicalBasket036.TryBuy([(A,x,22),(A,x,22)],cargo,3,22,false,ref buyer,ref seller)==LocalPurchaseResult.MissingOrAmbiguousLot &&
   buyer==200 && seller==100 && Total(A)==2,"aliased lot");
C(PhysicalBasket036.TryBuy(stock,cargo,3,22,false,ref buyer,ref seller)==LocalPurchaseResult.Delivered &&
   buyer==134 && seller==166 && Total(A)==0 && Total(B)==0 && Total(cargo)==3,"exact physical cart");
C(PhysicalBasket036.TryBuy(stock,cargo,3,22,false,ref buyer,ref seller)!=LocalPurchaseResult.Delivered &&
   buyer==134 && seller==166 && Total(cargo)==3,"stale cart replay");
Console.WriteLine("PASS 6 physical basket checks, including split-lot checkout and unchanged retry");