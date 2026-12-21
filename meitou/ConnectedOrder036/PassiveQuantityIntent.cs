using System;

namespace LivingEconomyBridge.ConnectedOrder;

/// Transient presentation handshake. No trade command, checkout, or save authority.
internal sealed class PassiveQuantityIntent<T> where T:notnull
{
    enum Phase { Ready, Clicked, Verified, Open, Answered, Finished }
    internal sealed record Offer(Guid Nonce,T Basis,long Tick);
    readonly object gate=new();
    Offer? offer;
    Phase phase;
    long expiry,lastTick;
    int answer;
    internal void Clear(){lock(gate){offer=null;}}
    internal int Observe(T? basis,long tick)
    {
       lock(gate){
          if(basis is null||tick<0){offer=null;return 0;}
          if(offer is not {} p||!Equals(p.Basis,basis)||tick<p.Tick||
             tick<lastTick||phase is not (Phase.Ready or Phase.Finished)&&tick>=expiry){
              offer=new(Guid.NewGuid(),basis,tick);lastTick=tick;phase=Phase.Ready;answer=0;return 0;
          }
          lastTick=tick;
          if(phase==Phase.Clicked){phase=Phase.Verified;return 0;}
          if(phase==Phase.Answered){phase=Phase.Finished;return answer==5?answer:0;}
          return 0;
       }
    }
    internal Offer? Visible(T basis)
    {lock(gate)return phase==Phase.Ready&&offer is {} x&&Equals(x.Basis,basis)?x:null;}
    internal bool Pick(Guid nonce)
    {
       lock(gate){
         if(offer is not {} p||phase!=Phase.Ready||p.Nonce!=nonce)return false;
         phase=Phase.Clicked;expiry=lastTick>long.MaxValue-300?long.MaxValue:lastTick+300;
         return true;
       }
    }
    internal Offer? TakeOpen(T basis)
    {
       lock(gate){
         if(offer is not {} p||phase!=Phase.Verified||!Equals(p.Basis,basis))return null;
         phase=Phase.Open;return p;
       }
    }
    internal bool Reply(Offer issued,int quantity)
    {
       lock(gate){
         if(phase!=Phase.Open||!ReferenceEquals(offer,issued))return false;
         phase=Phase.Answered;answer=quantity;return true;
       }
    }
}
