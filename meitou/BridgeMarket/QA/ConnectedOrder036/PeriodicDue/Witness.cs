using System;
using System.Collections.Generic;
using System.Linq;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Trading;

public sealed class Tz06RestockWitness : IMod
{
    public void Initialize(ModContext context)
    {
        string? path=Environment.GetEnvironmentVariable("LEB_LIMIT_SAVE");
        string? mode=Environment.GetEnvironmentVariable("LEB_LIMIT_MODE");
        if(path is not null&&mode is ("m02_guarded" or "m02_guarded_C" or "m02_unlicensed_C"))
            context.AddSystem("tz06-restock-due-timer-witness",_=>new Probe(path,mode!="m02_unlicensed_C",mode.EndsWith("_C",StringComparison.Ordinal),context.Log),SystemAnchor.End);
    }

    sealed class Probe(string save,bool guard,bool useRefillControl,Action<string> log):ITickSystem
    {
        string Target=>useRefillControl?"18.35:11-rebirth-INGAME":"18.35:17-rebirth-INGAME"; string Adjacent=>useRefillControl?"18.35:17-rebirth-INGAME":"18.35:11-rebirth-INGAME";
        ulong Stable=>useRefillControl?3681820066925510662UL:3681820066925510657UL;
        long at, targetCats, buyerCats, targetFills, adjacentFills;
        string? physical;
        bool done;
        static string? ReadShelf(World w,Shop shop)
        {
            if(shop.Containers.Count==0)return null;
            var rows=new List<string>();
            foreach(var k in shop.Containers)
            {
                if(w.Fixtures.Find(k) is not {Contents:{} inv})return null;
                foreach(var i in inv.All())
                    rows.Add(FormattableString.Invariant($"{k}:{i.Record}:{i.MaterialId}:{i.ColourId}:{i.Section}:{i.X}:{i.Y}:{i.Quantity}:{i.Quality:R}:{i.Charges:R}"));
            }
            return string.Join("\n",rows.Order(StringComparer.Ordinal));
        }
        public void SlowWorld(World w)
        {
            if(done||w.Tick<600||w.Settings.Server is not null||w.Players.Seats.Count!=1||
                !string.Equals(w.Start.SaveFolder,save,StringComparison.OrdinalIgnoreCase))return;
            var a=w.Squads.All.Where(x=>x.Shop?.Building==Target).Take(2).ToArray();
            var b=w.Squads.All.Where(x=>x.Shop?.Building==Adjacent).Take(2).ToArray();
            if(a is not [var target]||b is not [var adjacent]||target.Shop is not {} ts||adjacent.Shop is not {} cs||
                target.Leader!=w.LastingIds.Find(new(Stable))||ts.Fills<=0||cs.Fills<=0||ReadShelf(w,ts) is not {} now)
            {
                if(w.Tick>4800){done=true;log("TZ06_M02_END pass=False reason=native-pair-not-ready");}
                return;
            }
            if(at==0)
            {
                at=w.Tick+1;targetCats=target.Money;buyerCats=w.Player.Money;targetFills=ts.Fills;adjacentFills=cs.Fills;physical=now;
                ts.NextRestockTick=at;cs.NextRestockTick=at;
                log("TZ06_M02_TIMERS armed=True inventoryWrites=False");
                return;
            }
            if((!useRefillControl&&cs.Fills<=adjacentFills||!guard&&ts.Fills<=targetFills)&&w.Tick<at+2300)return;
            bool targetState=guard?ts.Fills==targetFills&&ts.NextRestockTick==at&&targetCats==target.Money&&physical==now
                :ts.Fills>targetFills&&ts.NextRestockTick>at;
            bool ok=targetState&&(useRefillControl||cs.Fills>adjacentFills)&&buyerCats==w.Player.Money;
            done=true;
            log($"TZ06_M02_END pass={ok} targetProtected={guard} targetFills={targetFills}->{ts.Fills} adjacentFills={adjacentFills}->{cs.Fills} targetPhysicalSame={physical==now} buyerUnchanged={buyerCats==w.Player.Money}");
        }
    }
}
