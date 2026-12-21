using System;
using Rules=LivingEconomyBridge.ConnectedOrder.NativeCliShelfFinalizerRules;

var cmd=new Command("same fields");var alias=cmd with {};
var scope=new object();var world=new object();var trade=new object();
var f=new Rules.Frame(scope,world,trade,556,4);
object[] batch=[new object(),cmd];
var pre=new Rules.Physical(true,556,0,3,2,897,3525);
var post=new Rules.Physical(true,556,3,0,2,807,3615);
var a=new Rules.Captured<string>(f,batch,cmd,"buyer","seller","sku",pre);
var e=new Rules.NativeEvent<string>(true,true,false,"buyer","seller","sku",556,3,90);
var b=new Rules.Current<string>(f,batch,true,true,false,null,1,e);
int total=0;
void Check(bool ok,string name){if(!ok)throw new Exception(name);total++;}
void Frozen(Rules.Current<string> now,string reason){
    Check(!Rules.MayReadPost(a,now),reason+" suppresses post read");
    Check(Rules.Complete(a,now,post)==Rules.Outcome.UnknownFrozen,reason+" freezes even with matching counts");
}
void BadPost(Rules.Physical? tail,string reason)=>
    Check(Rules.Complete(a,b,tail)==Rules.Outcome.UnknownFrozen,reason+" freezes");
Check(Rules.MayReadPost(a,b)&&Rules.Complete(a,b,post)==Rules.Outcome.Exact,"structural positive (no native event/game)");
Frozen(b with{EventCount=2},"duplicate sale");
Frozen(b with{EventCount=0},"zero sales");
Frozen(b with{Event=null},"unavailable event");
Frozen(b with{Event=e with{Buyer="else"}},"wrong buyer");
Frozen(b with{Event=e with{Seller="else"}},"wrong seller");
Frozen(b with{Event=e with{Record="else"}},"wrong record");
Frozen(b with{Event=e with{Units=2}},"partial qty");
Frozen(b with{Event=e with{Paid=89}},"wrong price");
Frozen(b with{Event=e with{Tick=555}},"wrong sale tick");
Frozen(b with{Event=e with{WindowBuy=false}},"wrong sale kind");
Frozen(b with{Event=e with{Buyback=true}},"buyback");
Frozen(b with{Event=e with{Delivered=false}},"not delivered");
Frozen(b with{Frame=null},"normal frame gone");
Frozen(b with{Frame=f with{Scope=new object()}},"same tick distinct normal scope");
Frozen(b with{Frame=f with{World=new object()}},"other world");
Frozen(b with{Frame=f with{Trade=new object()}},"other trade");
Frozen(b with{Frame=f with{Tick=557}},"other engine tick");
Frozen(b with{Frame=f with{Thread=5}},"other engine thread");
Frozen(b with{OriginalRan=false},"original skipped");
Frozen(b with{ExclusiveNormalPhase=false},"phase or patch exclusivity lost");
Frozen(b with{Invalid=true},"nested original poisoned");
Frozen(b with{Failure=new Exception("synthetic original failure")},"original failed");
Frozen(b with{Batch=new object[]{batch[0],cmd}},"identical contents but list ref cloned");
Check(cmd==alias&&!ReferenceEquals(cmd,alias),"value-equal command alias setup");
batch[1]=alias;Frozen(b,"aliased command ref");
batch[0]=cmd;batch[1]=cmd;Frozen(b,"same command reference twice");
batch[0]=new object();batch[1]=cmd;
BadPost(null,"unknown physical settlement");
BadPost(post with{ExactSameScope=false},"post source unknown");
BadPost(post with{Tick=557},"post phase lost");
BadPost(post with{BuyerUnits=2},"bag partial");
BadPost(post with{Shelf=1},"shelf partial");
BadPost(post with{Depot=1},"depot drift");
BadPost(post with{BuyerCats=806},"buyer purse drift");
BadPost(post with{SellerCats=3614},"seller purse drift");
Check(Rules.Complete(a with{Before=pre with{BuyerUnits=long.MaxValue}},b,post)==Rules.Outcome.UnknownFrozen,"overflow denied");
Console.WriteLine($"PASS {total} pure structural assertions; fake facts only, no game or dispatch.");
sealed record Command(string Fields);
