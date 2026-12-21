using System;

namespace LivingEconomyBridge.ConnectedOrder;

/// Only typed evidence from a native confirmation bench. Nothing in this type
/// can issue a trade command, touch a purse or turn a response into an order.
internal sealed class ShelfConfirmationBench<T> where T:class
{
    enum Phase { Ready, Presented, Answered }
    internal sealed record Prompt(Guid Selection,Guid Nonce,T Basis,long Issued,long Expires);
    internal sealed record Evidence(Prompt Prompt,bool Yes,long VerifiedTick);
    readonly object gate=new();
    readonly Func<T,T,bool> exact;
    Prompt? pending;
    Phase phase;
    long lastTick,lastIssued=-1,lastSelected=-1;
    object? previousWorld;
    bool reply;
    internal ShelfConfirmationBench(Func<T,T,bool> same)=>exact=same;

    internal void Clear(){lock(gate){pending=null;}}
    internal bool Offer(Guid selection,T basis,object world,long verifiedSelectionTick,long tick,long selectionDeadline)
    {
       lock(gate){
          if(world is null||pending is not null||selection==Guid.Empty||verifiedSelectionTick<0||
             tick<verifiedSelectionTick||tick-verifiedSelectionTick>1||tick>=selectionDeadline)return false;
          if(!ReferenceEquals(previousWorld,world)){previousWorld=world;lastSelected=lastIssued=-1;}
          if(tick<=lastIssued||verifiedSelectionTick<=lastSelected)return false;
          lastSelected=verifiedSelectionTick;
          long cap=tick>long.MaxValue-300?long.MaxValue:tick+300;
          pending=new(selection,Guid.NewGuid(),basis,tick,Math.Min(cap,selectionDeadline));lastTick=lastIssued=tick;
          phase=Phase.Ready;return true;
       }
    }
    internal Evidence? Observe(T? basis,long tick)
    {
       lock(gate){
          if(pending is not {} p)return null;
          if(basis is null||!exact(p.Basis,basis)||tick<lastTick||tick>=p.Expires){pending=null;return null;}
          lastTick=tick;
          if(phase!=Phase.Answered)return null;
          pending=null;return new(p,reply,tick);
       }
    }
    internal Prompt? Present(T current)
    {
       lock(gate){
          if(phase!=Phase.Ready||pending is not {} p||!exact(p.Basis,current))return null;
          phase=Phase.Presented;return p;
       }
    }
    internal bool Reply(Prompt issued,bool yes)
    {
       lock(gate){
          if(phase!=Phase.Presented||!ReferenceEquals(pending,issued))return false;
          phase=Phase.Answered;reply=yes;return true;
       }
    }
}
