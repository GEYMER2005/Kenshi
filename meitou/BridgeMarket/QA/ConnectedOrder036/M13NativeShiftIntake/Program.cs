using System;

static class Program
{
 static Binding B()=>new(new(),new(),new(),new(),new(),new(),new(),"npc-1","hand","home","site","recipe","stone","material",2);
 static Scope S(Binding b,long t)=>new(b,t,true,true,false,false);
 static void Check(bool g,string n){if(!g)throw new Exception(n);Console.WriteLine("STRUCTURAL_TEST "+n);}
 static bool Work(ShiftIntake g,Binding b,int at)=>g.Bed(S(b,at),true,true)&&g.Awake(S(b,at+5),true,true)&&g.Work(S(b,at+9),true,true,true);
 static Flow F(Binding b,object lot)=>new("stone",2,0,"material",0,1,b.OutputGrid,lot);
 static bool Produce(ShiftIntake g,Binding b,int at,Flow f)=>g.Output(S(b,at+10),S(b,at+9),f,true,true);
 static bool Done(ShiftIntake g,Binding b,int at,object lot)
 {
  return g.Deliver(S(b,at+11),S(b,at+10),new("material",lot,b.OutputGrid,b.DestinationGrid,1,0,0,1),true);
 }
 static void Main(){
  var b=B();var g=new ShiftIntake(b);var lot=new object();
  Check(g.Bed(S(b,1),true,true)&&g.IndependentlyCompleted==0,"bed-only");
  g=new(b);Check(Work(g,b,1)&&Produce(g,b,1,F(b,lot))&&Done(g,b,1,lot)&&g.IndependentlyCompleted==1&&!g.ReadyForThree,"one-structurally-complete");
  var lot2=new object();var lot3=new object();
  Check(Work(g,b,20)&&Produce(g,b,20,F(b,lot2))&&Done(g,b,20,lot2)&&Work(g,b,40)&&Produce(g,b,40,F(b,lot3))&&Done(g,b,40,lot3)&&g.ReadyForThree&&g.IndependentlyCompleted==3,"three-distinct-structural-intervals");
  Check(Work(g,b,60)&&!Produce(g,b,60,F(b,lot))&&g.Closed&&!g.ReadyForThree,"same-reference-replay-closes");
  g=new(b);Check(!g.Bed(S(b,1) with {Forced=true},true,true)&&g.Closed,"forced");
  g=new(b);Check(!g.Bed(S(b,1) with {NaturallyAssigned=false},true,true)&&g.Closed,"not-natively-assigned");
  g=new(b);Check(g.Bed(S(b,1),true,true)&&!g.Awake(S(b,1),true,true)&&g.Closed,"overlapping-tick");
  g=new(b);Check(g.Bed(S(b,1),true,true)&&!g.Bed(S(b,2),true,true)&&g.Closed,"overlapping-cycle");
  g=new(b);Check(Work(g,b,1)&&!Produce(g,b,1,F(b,lot) with {OutputVariant="wrong-variant"})&&g.Closed,"wrong-output-variant");
  g=new(b);Check(Work(g,b,1)&&!g.Output(S(b,11) with {Competitor=true},S(b,10),F(b,lot),true,true)&&g.Closed,"competing-operator");
  g=new(b);Check(Work(g,b,1)&&!g.Output(S(b,12),S(b,10),F(b,lot),true,true)&&g.Closed,"non-continuous-physical-edge");
  g=new(b);Check(Work(g,b,1)&&Produce(g,b,1,F(b,lot))&&!Done(g,b,1,new())&&g.Closed,"wrong-physical-lot");
  g=new(b);Check(Work(g,b,1)&&Produce(g,b,1,F(b,lot))&&!g.Monitor(S(b,12) with {Active=false})&&g.Closed,"offscreen");
  g=new(b);Check(Work(g,b,1)&&!Produce(g,b,1,F(b,lot) with {OutputGrid=new()})&&g.Closed,"wrong-output-grid");
  g=new(b);Check(Work(g,b,1)&&Produce(g,b,1,F(b,lot))&&!g.Deliver(S(b,12),S(b,11),new("material",lot,b.OutputGrid,new(),1,0,0,1),true)&&g.Closed,"wrong-destination-grid");
  var cold=b with {World=new(),Cold=new()};g=new(b);Check(Work(g,b,1)&&!g.Monitor(S(cold,11))&&g.Closed&&new ShiftIntake(cold).IndependentlyCompleted==0,"cold-reset-no-replay");
  Console.WriteLine("NO_NATIVE_GAMEPLAY_OR_WAGE_PROOF");
 }
}
