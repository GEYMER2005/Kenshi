namespace Leb.BatchQa;

// Contract-only model for a future independently rebuilt client. No native session type or runtime mount.
internal enum EndKind { Positive, Negative, PartialFault }
internal sealed record Terminal(long EventTick, EndKind Kind);
internal readonly record struct Cut(long WorldTick, long PublishedTick, long ClockTicks, Terminal? End);
internal readonly record struct Reply(long Tick, int TicksRun, Terminal? End);
internal static class BatchDriver
{
    // Each adapter call is ONE native tick with publish=true, views=true,
    // advancing the host clock only if the native tick completed. Never call it after terminal.
    internal static Reply Run(int requested, Func<Cut> read, Action onePublishedTick)
    {
        if(requested is <1 or >150)throw new InvalidOperationException("invalid request");
        var start=read();var previous=start;
        if(start.End is not null||start.WorldTick<0||start.PublishedTick!=start.WorldTick)throw new InvalidOperationException("not a fresh published cut");
        for(int i=0;i<requested;i++)
        {
            onePublishedTick();
            var next=read();
            if(next.End is {Kind:EndKind.PartialFault} fault)
            {
                // No clock advance/published tick can be called complete. No positive receipt or ordinary final-tick claim.
                if(fault.EventTick!=previous.WorldTick||next.WorldTick!=previous.WorldTick||next.ClockTicks!=previous.ClockTicks||next.PublishedTick!=previous.PublishedTick)
                    throw new InvalidOperationException("partial fault advanced clock or published");
                throw new InvalidOperationException("partial native fault; no completed cut");
            }
            if(next.WorldTick!=previous.WorldTick+1||next.ClockTicks!=previous.ClockTicks+1||next.PublishedTick!=next.WorldTick)
                throw new InvalidOperationException("native one-tick cut/clock/publication mismatch");
            if(next.End is {} end)
            {
                if(end.EventTick!=previous.WorldTick)throw new InvalidOperationException("terminal tick mismatch");
                return new(next.WorldTick,i+1,end);
            }
            previous=next;
        }
        return new(previous.WorldTick,requested,null);
    }
}
internal static class WireReceipt
{
    internal static void Verify(long start,int requested,long actualTick,int ticksRun,long printedTick,int printedCount,Terminal? independentlyParsed,long? observedTick)
    {
        if(start<0||requested is <1 or >150||ticksRun<1||ticksRun>requested||actualTick!=checked(start+ticksRun)||printedTick!=actualTick||printedCount!=ticksRun)
            throw new InvalidOperationException("native response/stdout mismatch");
        if(independentlyParsed is null)
        {
            if(ticksRun!=requested||observedTick is not null)throw new InvalidOperationException("short cut without terminal");
            return;
        }
        if(independentlyParsed.Kind==EndKind.PartialFault||actualTick!=checked(independentlyParsed.EventTick+1)||observedTick!=actualTick)
            throw new InvalidOperationException("terminal/final paused cut mismatch");
    }
}
internal static class Tests
{
    static int checks;
    static void Check(bool yes,string label){if(!yes)throw new Exception(label);Console.WriteLine("PASS "+label);checks++;}
    static void Reject(Action action,string label){try{action();}catch(InvalidOperationException){Check(true,label);return;}throw new Exception(label);}
    static void Main()
    {
        foreach(var kind in new[]{EndKind.Positive,EndKind.Negative})
        foreach(var offset in new[]{1,17,150})
        {
            Cut c=new(100,100,100,null);int attempts=0;
            var reply=BatchDriver.Run(150,()=>c,()=>{
                if(c.End is not null)throw new Exception("post terminal state change");
                ++attempts; long t=c.WorldTick;
                c=new(t+1,t+1,c.ClockTicks+1,attempts==offset?new(t,kind):null);
            });
            Check(attempts==offset&&reply.TicksRun==offset&&reply.Tick==100+offset&&reply.End?.Kind==kind&&c.PublishedTick==reply.Tick&&c.ClockTicks==reply.Tick,$"{kind} terminal at {offset}: no extra simulation, publication or clock advancement");
            WireReceipt.Verify(100,150,reply.Tick,reply.TicksRun,reply.Tick,reply.TicksRun,reply.End,reply.Tick);
            Check(true,"independent wire terminal accepted");
            Reject(()=>BatchDriver.Run(150,()=>c,()=>throw new Exception("called after terminal")),"reject batch at already terminal cut");
        }
        Cut ordinary=new(100,100,100,null);
        var completed=BatchDriver.Run(150,()=>ordinary,()=>ordinary=new(ordinary.WorldTick+1,ordinary.PublishedTick+1,ordinary.ClockTicks+1,null));
        WireReceipt.Verify(100,150,completed.Tick,completed.TicksRun,completed.Tick,completed.TicksRun,null,null);
        Check(completed.Tick==250,"ordinary complete batch keeps every tick");
        Cut partial=new(100,100,100,null);int calls=0;
        Reject(()=>BatchDriver.Run(150,()=>partial,()=>{++calls;partial=partial with {End=new(100,EndKind.PartialFault)};}),"partial fault cannot yield complete receipt");
        Check(calls==1&&partial.ClockTicks==100&&partial.WorldTick==100&&partial.PublishedTick==100,"partial fault never advances clock or retries");
        Cut wrong=new(100,100,100,null);
        Reject(()=>BatchDriver.Run(150,()=>wrong,()=>wrong=new(101,100,101,new(100,EndKind.Positive))),"positive terminal without published terminal snapshot refused");
        wrong=new(100,100,100,null);
        Reject(()=>BatchDriver.Run(150,()=>wrong,()=>wrong=new(101,101,102,new(100,EndKind.Positive))),"host clock extra advance refused");
        Reject(()=>WireReceipt.Verify(100,150,117,17,117,17,null,null),"short wire cut without END refused");
        Reject(()=>WireReceipt.Verify(100,150,117,17,117,150,new(116,EndKind.Positive),117),"stdout requested rather than actual count refused");
        Reject(()=>WireReceipt.Verify(100,150,117,17,117,17,new(115,EndKind.Negative),117),"post END simulation refused");
        Reject(()=>WireReceipt.Verify(100,150,117,17,117,17,new(116,EndKind.Positive),116),"stale final publication refused");
        Reject(()=>WireReceipt.Verify(100,150,117,17,117,17,new(116,EndKind.PartialFault),117),"partial fault cannot become ordinary final tick");
        Console.WriteLine($"PASS {checks} contract-only checks; no native client build or launch.");
    }
}
