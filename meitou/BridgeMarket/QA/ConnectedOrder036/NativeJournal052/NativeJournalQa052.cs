using System;
using System.IO;
using System.Linq;
using LivingEconomyBridge.ConnectedOrder;
using Meitou.Modding;
using Meitou.Simulation;

public sealed class NativeJournalQa052 : IMod
{
    public void Initialize(ModContext ctx)
    {
        var path=Environment.GetEnvironmentVariable("LEB052_JOURNAL_QA_SLOT");
        var mode=Environment.GetEnvironmentVariable("LEB052_JOURNAL_QA_MODE");
        if(path is null||!Path.IsPathFullyQualified(path)||!Path.GetFileName(path).StartsWith("Bridge-QA-Journal052-",StringComparison.Ordinal)||
           mode is not ("seed" or "cold"))return;
        ctx.AddSystem("leb-native-journal-052",_=>new Check(ctx.Log,path,mode),SystemAnchor.End);
    }

    sealed class Check(Action<string> log,string authorized,string mode) : ITickSystem,IModSaveData
    {
        const string Lineage="journal-052-qa";
        PreparedCustodyJournal? journal;
        byte[]? pending;
        bool done;
        bool Valid(PreparedCustodyJournal.State s)=>s.Revision==0&&s.Payload=="empty"||s.Revision==1&&s.Payload=="checkpoint";
        public void Read(Stream stream)
        {
            using var copy=new MemoryStream();
            byte[] buf=new byte[4096];
            for(int n;(n=stream.Read(buf,0,buf.Length))>0;)
            {
                if(copy.Length+n>CustodySaveFence.Limit)throw new InvalidDataException("oversize isolated QA data");
                copy.Write(buf,0,n);
            }
            pending=copy.ToArray();
        }
        public void Write(Stream stream)=>(journal??throw new InvalidDataException("QA journal not initialized")).Write(stream);
        public void SlowWorld(World w)
        {
            if(done||w.Tick<150||w.Settings.Server is not null||w.Players.Seats.Count!=1||
                !string.Equals(w.Start.SaveFolder,authorized,StringComparison.OrdinalIgnoreCase))return;
            var id=w.Players.Seats[0].Selection.FirstOrDefault();
            if(!w.Characters.TryResolveNext(id,out var slot)||w.Characters.Cold(slot) is not {IsPlayer:true,Inventory:{} bag})return;
            done=true;
            var stable=mode=="seed"?w.LastingIds.GetOrGive(id).Value:w.Characters.Cold(slot)!.LastingId.Value;
            if(stable==0){log("LEB052_NATIVE_JOURNAL FAIL no anchor");return;}
            journal=new(authorized,Lineage,stable,Valid);
            var zero=new PreparedCustodyJournal.State(1,Lineage,stable,0,"empty");
            var one=zero with {Revision=1,Payload="checkpoint"};
            var cash=w.Player.Money;
            var count=bag.All().Sum(x=>(long)x.Quantity);
            int called=0;
            if(mode=="seed")
            {
                bool started=pending is null&&journal.TryEnrollVirgin(w,zero,true);
                bool applied=started&&journal.TryApply(w,0,one,()=>{called++;return PreparedCustodyJournal.ApplyResult.Committed;});
                bool read=applied&&journal.BoundSnapshot(w)==one;
                log($"LEB052_NATIVE_JOURNAL seed pass={read&&called==1&&cash==w.Player.Money&&count==bag.All().Sum(x=>(long)x.Quantity)} anchor={stable} phase={journal.Current} callbacks={called}");
                return;
            }
            if(pending is null){log("LEB052_NATIVE_JOURNAL FAIL missing mod data");return;}
            using(var input=new MemoryStream(pending,false))journal.Read(input);
            var before=journal.BoundSnapshot(w);
            bool duplicate=journal.TryApply(w,0,one,()=>{called++;return PreparedCustodyJournal.ApplyResult.Committed;});
            log($"LEB052_NATIVE_JOURNAL cold pass={before==one&&!duplicate&&called==0&&cash==w.Player.Money&&count==bag.All().Sum(x=>(long)x.Quantity)} revision={before?.Revision} callbacks={called} phase={journal.Current}");
        }
    }
}
