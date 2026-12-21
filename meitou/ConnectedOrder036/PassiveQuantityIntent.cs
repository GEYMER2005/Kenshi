using System;

namespace LivingEconomyBridge.ConnectedOrder;

/// Transient presentation handshake. No trade command, checkout, or save authority.
internal sealed class PassiveQuantityIntent<T> where T:notnull
{
    enum Phase { Ready, Clicked, Verified, Open, Answered, Finished }
    internal sealed record Offer(Guid Nonce,T Basis,long Tick);
    internal sealed record Completed(Offer Selected,long VerifiedTick,long Deadline);
    readonly object gate=new();
    Offer? offer;
    Phase phase;
    long expiry,lastTick,finishedTick;
    bool issued;
    int answer;
    internal void Clear(){lock(gate){offer=null;}}
    internal int Observe(T? basis,long tick)
    {
       lock(gate){
          if(basis is null||tick<0){offer=null;return 0;}
          if(offer is not {} p||!Equals(p.Basis,basis)||tick<p.Tick||
             tick<lastTick||phase is not (Phase.Ready or Phase.Finished)&&tick>=expiry){
              offer=new(Guid.NewGuid(),basis,tick);lastTick=tick;phase=Phase.Ready;answer=0;issued=false;return 0;
          }
          lastTick=tick;
          if(phase==Phase.Clicked){phase=Phase.Verified;return 0;}
          if(phase==Phase.Answered){phase=Phase.Finished;finishedTick=tick;return answer==5?answer:0;}
          return 0;
       }
    }
    // No consumer can derive this capability from the diagnostic value/log.
    // The issuing bridge may claim only the exact serially finished selection.
    internal Completed? TakeCompleted(T basis,long tick)
    {
       lock(gate){
          if(offer is not {} p||phase!=Phase.Finished||issued||answer!=5||
             !Equals(p.Basis,basis)||tick<finishedTick||tick>=expiry||tick-finishedTick>1)return null;
          issued=true;
          return new(p,finishedTick,expiry);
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
