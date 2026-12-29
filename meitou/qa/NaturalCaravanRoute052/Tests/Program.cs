using System.Numerics;
using LivingEconomyBridge.Qa;
int n=0;void Check(bool yes,string msg){if(!yes)throw new Exception(msg);Console.WriteLine("PASS "+msg);n++;}
RouteGate Begin(){var g=new RouteGate(10);Check(g.Pulse(10,new(0,0,0),10,10,10,-1,10,true,false,true),"actual origin baseline");return g;}
bool Step(RouteGate g,int t,int town,int b,int c,int left=10,int dest=20,bool wandering=true,bool continuous=true)=>g.Pulse(t,new((t-10)*20,0,0),town,b,c,left,dest,wandering,true,continuous);
var g=Begin();Check(Step(g,11,10,10,10)&&g.State==RouteGate.Stage.NamedTarget,"native distinct target from last-left source");
Check(Step(g,12,-1,-1,-1)&&g.State==RouteGate.Stage.Departed,"actual outside departure");for(int t=13;t<=17;t++)Check(Step(g,t,-1,-1,-1),"continuous native motion");
Check(Step(g,18,20,20,20)&&g.State==RouteGate.Stage.Arrived&&g.Travel>=100,"same exact retained cargo arrives in both native town registries");
g=Begin();Check(!Step(g,11,-1,-1,-1,left:-1)&&g.State==RouteGate.Stage.Refused,"route cannot be inferred merely from motion");
g=Begin();Check(Step(g,11,-1,-1,-1)&&!Step(g,12,30,30,30),"wrong actual city rejected");
g=Begin();Check(Step(g,11,-1,-1,-1)&&!Step(g,12,-1,-1,-1,dest:30),"native redirected route refused");
g=Begin();Check(Step(g,11,-1,-1,-1)&&!Step(g,12,-1,-1,-1,continuous:false),"unloaded/changed cargo refused");
g=Begin();Check(Step(g,11,-1,-1,-1)&&!Step(g,13,-1,-1,-1),"missing tick refused");
g=Begin();Check(!g.Pulse(11,new(31,0,0),-1,-1,-1,10,20,true,true,true),"implausible one tick motion refused");
g=Begin();Check(Step(g,11,-1,-1,-1)&&Step(g,12,20,-1,-1)&&g.State!=RouteGate.Stage.Arrived,"geometric arrival alone not native committed arrival");
Console.WriteLine($"PASS {n} detached route guards");
