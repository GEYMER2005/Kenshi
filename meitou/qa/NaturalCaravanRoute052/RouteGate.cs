using System;
using System.Numerics;
namespace LivingEconomyBridge.Qa;
// Detached chronology only, actual native scope/identity/stock verified separately per tick.
internal sealed class RouteGate(int origin)
{
    internal enum Stage { InOrigin, NamedTarget, Departed, Arrived, Refused }
    internal Stage State{get;private set;}=Stage.InOrigin;
    internal int Target{get;private set;}=-1;
    internal string Reason{get;private set;}="no-native-target-after-origin";
    internal float Travel{get;private set;}
    long last=-1; Vector3 previous;
    internal bool Pulse(long tick,Vector3 position,int town,int boardTown,int characterTown,int traderLeft,int destination,bool wandering,bool destinationEligible,bool continuous)
    {
        if(State is Stage.Arrived or Stage.Refused)return State==Stage.Arrived;
        bool Refuse(string why){State=Stage.Refused;Reason=why;return false;}
        if(!continuous||!float.IsFinite(position.X)||!float.IsFinite(position.Y)||!float.IsFinite(position.Z)||tick<0)return Refuse("native-identity-or-cargo-discontinuous");
        if(last>=0){float delta=Vector3.Distance(previous,position);if(tick!=last+1||!float.IsFinite(delta)||delta>30)return Refuse("native-clock-or-motion-discontinuous");if(State==Stage.Departed)Travel+=delta;}
        previous=position;last=tick;
        if(State==Stage.InOrigin)
        {
            if(wandering&&traderLeft==origin&&destinationEligible&&destination>=0&&destination!=origin){Target=destination;State=Stage.NamedTarget;Reason="named-native-destination-awaiting-exit";}
            else if(town!=origin)return Refuse("left-origin-without-native-distinct-destination");
        }
        if(State==Stage.NamedTarget)
        {
            if(!wandering||destination!=Target||traderLeft!=origin)return Refuse("native-target-or-trader-left-changed");
            if(town!=origin)
            {
                if(town>=0)return Refuse("native-origin-to-other-city-without-outside-cut");
                State=Stage.Departed;Reason="native-departure-no-arrival-yet";
            }
        }
        else if(State==Stage.Departed)
        {
            if(town>=0&&town!=Target)return Refuse("native-entered-different-city");
            if(town==Target&&boardTown==Target&&characterTown==Target&&Travel>=100)
            {State=Stage.Arrived;Reason="same-loaded-native-cargo-origin-departure-arrival";return true;}
            if(town!=Target&&(!wandering||traderLeft!=origin||destination!=Target))return Refuse("native-route-changed-before-arrival");
            // Native package can turn to bar once physically inside destination. It still must agree with board and status.
            if(town==Target&&destination>=0&&destination!=Target)return Refuse("native-different-destination-at-arrival");
        }
        return true;
    }
}
