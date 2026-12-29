using System;
using System.Numerics;
using LebProducerDiscovery052;
using static LebProducerDiscovery052.ApproachGate;
int checks=0;
void Check(bool ok,string name){if(!ok)throw new Exception(name);checks++;}
Vector3 from=new(0,0,0),to=new(100,0,0);
PathCut good=new(true,false,false,false,2,[from,to]);
bool Safe(Vector3 v)=>MathF.Abs(v.Y)<=1;
Check(Exact(good,from,to,Safe),"exact full native normalized path");
Check(!Exact(good with{Exact=1},from,to,Safe),"inexact tail");
Check(!Exact(good with{DeadEnd=true},from,to,Safe),"dead-end path");
Check(!Exact(good with{Provisional=true},from,to,Safe),"provisional");
Check(!Exact(good with{Unreachable=true},from,to,Safe),"unreachable");
Check(!Exact(good,from,to,v=>v.X<40||v.X>60),"between-points blocked surface");
Check(!Exact(good,from,new(105,0,0),Safe),"wrong destination");
Check(!Exact(good with{Points=[new(7,0,0),to]},from,to,Safe),"wrong origin");
Check(ActualMove(from,new(1,0,0),1,2),"one native motion edge");
Check(!ActualMove(from,new(100,0,0),1,2),"teleport-like jump");
Check(!ActualMove(from,to,1,100),"missing native motion frames");
Check(Arrived(from,to,to,2,true,true,true),"real donor arrival");
Check(!Arrived(from,to,to,1,true,true,true),"one motion frame");
Check(!Arrived(from,to,to,2,false,true,true),"still walking");
Check(!Arrived(from,to,to,2,true,true,false),"native contact absent");
Check(!Arrived(from,new(95,0,0),to,2,true,true,true),"outside exact contact");
var s=new object();var r=new object();var i=new object();
Discovery.Pair Cut(long tick,int stock,int available=3,string sku="native-item",object? source=null)
{
    var scope=new Discovery.Scope("town","owner","site-src","site-dst");
    var section=new Discovery.Input(i,0,sku,2,6,0,0,0,available,true,true);
    return Discovery.Find(scope,[new(source??s,"town","owner",scope.Source,"same-data",true,new(sku,stock,10),[]),
      new(r,"town","owner",scope.Recipient,"same-data",true,null,[section])],tick,7)!;
}
var original=Cut(1,1);
Check(Continuous(original,Cut(2,2),1),"incumbent native source increased without debit");
Check(!Continuous(original,Cut(2,1),2),"source debit refused");
Check(!Continuous(original,Cut(2,2,available:4),1),"recipient section changed");
Check(!Continuous(original,Cut(2,2,sku:"another"),1),"recipe changed");
Check(!Continuous(original,Cut(2,2,source:new()),1),"same data different physical source");
Check(!Continuous(original,Cut(0,2),1),"stale world tick");
Console.WriteLine($"PASS {checks} pure approach path/custody-free continuity tests.");
