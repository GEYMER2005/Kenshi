using System;
using System.Linq;
using System.Numerics;
using System.Reflection;
using Meitou.Data.Gameplay.Ai;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Trading;

public sealed class NativeSeatAudit : IMod
{
    public void Initialize(ModContext c)
    {
        if(Environment.GetEnvironmentVariable("LEB_LIMIT_SAVE") is {} save&&
           Environment.GetEnvironmentVariable("LEB_LIMIT_MODE")=="road_market_before"&&
           Environment.GetEnvironmentVariable("BRIDGE_QA_SEAT_EPOCH") is ("yes" or "no") and var expect)
            c.AddSystem("native-selected-buyer-seat-audit",_=>new Probe(save,expect=="yes",c.Log),SystemAnchor.End);
    }

    sealed class Probe(string save,bool expectEpoch,Action<string> log):ITickSystem
    {
        const string Counter="18.35:17-rebirth-INGAME";
        long nextMove,nextOpen,seen;
        bool done;
        public void SlowWorld(World w)
        {
            if(done||w.Tick<150||w.Settings.Server is not null||w.Players.Seats.Count!=1||
                !string.Equals(w.Start.SaveFolder,save,StringComparison.OrdinalIgnoreCase))return;
            if(w.Tick>9500){Finish(false,"native second buyer or seller unavailable");return;}
            var seat=w.Players.Seats[0];
            var selection=seat.Selection.Where(id=>w.Characters.TryResolveNext(id,out var i)&&i!=0&&
                 w.Characters.Cold(i) is {IsPlayer:true,Medical:{Dead:false,Incapacitated:false}}).Take(2).ToArray();
            if(selection is not [var buyer]||!w.Characters.TryResolveNext(buyer,out var bi)||seat.Held is not null)return;
            var shops=w.Squads.All.Where(x=>x.Shop?.Building==Counter).Take(2).ToArray();
            if(shops is not [var shop]||!w.Characters.TryResolveNext(shop.Leader,out var si)||
               w.Characters.Cold(si) is not {IsPlayer:false,Medical:{Dead:false,Incapacitated:false}}||
               w.SystemOf<TradeSystem>() is not {} trade)return;
            if(trade.PublishTrade() is {} view&&view.Customer==buyer&&view.Trader==shop.Leader){
                if(seen==0){seen=w.Tick;return;}
                if(w.Tick<seen+90)return;
                var loaded=AppDomain.CurrentDomain.GetAssemblies().Where(x=>x.GetName().Name=="LivingEconomyBridge.ConnectedOrder").Take(2).ToArray();
                var f=loaded is [var assembly]?assembly.GetType("LivingEconomyBridge.ConnectedOrder.ManagedCatalogNativeFooter")?
                    .GetMethod("EpochFor",BindingFlags.Static|BindingFlags.NonPublic):null;
                if(f?.Invoke(null,[w]) is not long epoch){Finish(false,"exact candidate epoch query missing");return;}
                Finish((epoch>0)==expectEpoch,$"nativeWindow=True buyerIndex={bi} soloSeat=True epoch={epoch}");
                return;
            }
            var at=w.Characters.Next[bi].Position;
            var seller=w.Characters.Next[si].Position;
            if(Vector3.DistanceSquared(at,seller)>95*95){
                if(w.Tick>=nextMove&&w.Characters.Cold(bi)?.OrderQueue.Count==0&&
                   w.Walkability.FloorNear(seller.X,seller.Z,seller.Y,14) is {} target){
                    nextMove=w.Tick+250;
                    var order=w.GiveOrder(buyer,TaskType.MoveCusOrdered,point:target);
                    log($"TZ06_SEAT_WALK nativeBuyerIndex={bi} verdict={order.Verdict}");
                }
                return;
            }
            if(w.Tick>=nextOpen){
                nextOpen=w.Tick+250;
                w.Defer(new OpenTrade(buyer,shop.Leader){Tick=w.Tick+1});
                log($"TZ06_SEAT_OPEN nativeBuyerIndex={bi} requested=True");
            }
        }
        void Finish(bool pass,string text){done=true;log($"TZ06_SEAT_END pass={pass} {text}");}
    }
}
