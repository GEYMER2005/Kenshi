using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Saving;

namespace LivingEconomyBridge.ConnectedOrder;

/// Single serial host for custody changes. Owns the cached encoded journal and a
/// separate native STATS fence. Not registered unless an explicit pilot opts in.
/// The payload policy must validate exact quotes, active/unloaded claims and all
/// retained terminal tombstones or keep the scope stopped.
internal sealed class PreparedCustodyJournal(string exactSaveFolder,string lineage,ulong anchor,
    Func<PreparedCustodyJournal.State,bool> validatePayload):IModSaveData
{
    const string Key="leb-connected-custody-epoch";
    internal sealed record State(int Schema,string Lineage,ulong Anchor,long Revision,string Payload);
    internal enum Phase { WaitingForNative, Ready, Frozen }
    internal enum ApplyResult { Committed, Unchanged, Reconcile }
    static readonly JsonSerializerOptions Options=new(){
        MaxDepth=6,RespectRequiredConstructorParameters=true,UnmappedMemberHandling=JsonUnmappedMemberHandling.Disallow
    };
    byte[]? body;
    State? snapshot;
    bool didRead,invalid,inside;
    internal Phase Current { get; private set; }=Phase.WaitingForNative;
    internal string? LastFault { get; private set; }

    static bool ExactProperties(JsonElement element)
    {
       if(element.ValueKind!=JsonValueKind.Object)return false;
       var keys=new System.Collections.Generic.HashSet<string>(StringComparer.Ordinal);
       return element.EnumerateObject().All(p=>keys.Add(p.Name));
    }
    bool IsState(State? value)=>value is not null&&value.Schema==1&&value.Lineage==lineage&&value.Anchor==anchor&&anchor!=0&&
        value.Revision>=0&&value.Payload is {Length:>0 and <=96_000}&&validatePayload(value);
    void Freeze(string reason="native fence does not attest cached state"){LastFault=reason;Current=Phase.Frozen;}

    public void Read(Stream input)
    {
       // Nested loads (including host callbacks) cannot clear the pending
       // transaction or publish another body for this native world.
       if(inside){Freeze("reentrant custody journal load");return;}
       inside=true;
       didRead=true;invalid=false;snapshot=null;System.Threading.Volatile.Write(ref body,null);
       Current=Phase.WaitingForNative;LastFault=null;
       try{
          using var target=new MemoryStream();
          byte[] chunk=new byte[4096];
          int n;
          while((n=input.Read(chunk,0,chunk.Length))>0){
              if(target.Length+n>CustodySaveFence.Limit){invalid=true;Freeze();return;}
              target.Write(chunk,0,n);
          }
          byte[] candidate=target.ToArray();
          using var doc=JsonDocument.Parse(candidate,new JsonDocumentOptions{MaxDepth=6});
          if(!ExactProperties(doc.RootElement)){invalid=true;Freeze();return;}
          var read=doc.RootElement.Deserialize<State>(Options);
          if(!IsState(read)){invalid=true;Freeze();return;}
          // Cache immutable input only; a read is not permission to move anything.
          if(Current==Phase.Frozen)return;
          snapshot=read;System.Threading.Volatile.Write(ref body,candidate);
       }catch(Exception e)when(e is JsonException or IOException or ArgumentException or InvalidOperationException or InvalidDataException){
          invalid=true;Freeze();
       }finally{inside=false;}
    }

    public void Write(Stream to)
    {
       // The save callback may run outside the world's serial phase: no world
       // reads or writes here. On uncertain state never replace prior data with empty.
       var cached=System.Threading.Volatile.Read(ref body)??throw new InvalidDataException("No validated custody journal");
       to.Write(cached);
    }

    internal State? BoundSnapshot(World world)=>TryBind(world)?snapshot:null;
    bool Anchor(World w,out CharacterId actor)
    {
       actor=CharacterId.None;
       if(anchor==0||w.Settings.Server is not null||w.Players.Seats.Count!=1||
          string.IsNullOrWhiteSpace(exactSaveFolder)||!Path.IsPathFullyQualified(exactSaveFolder)||
          !string.Equals(exactSaveFolder,w.Start.SaveFolder,OperatingSystem.IsWindows()?StringComparison.OrdinalIgnoreCase:StringComparison.Ordinal))return false;
       actor=w.LastingIds.Find(new(anchor));
       if(actor.IsNone||!w.Characters.TryResolveNext(actor,out var i)||!w.Characters.IsAlive(actor)||
           w.Characters.Cold(i) is not {IsPlayer:true,Medical:{Dead:false,HasStatsObject:true}} exact||
           exact.LastingId.Value!=anchor)return false;
       return true;
    }

    internal bool TryBind(World w)
    {
       if(invalid||Current==Phase.Frozen||inside||!Anchor(w,out var actor)||snapshot is not {} saved||body is not {} bytes)
          return false;
       inside=true;
       try{
          var native=w.SaveFields.String(actor,CharacterSaveRecord.Stats,Key);
          if(Current==Phase.Frozen)return false;
          if(CustodySaveFence.Match(native,lineage,saved.Revision,bytes)!=CustodySaveFence.Check.Exact){Freeze();return false;}
          // Preserve existing native field registration/rehydration on bind.
          if(!WriteExact(w,actor,native!,"native bind write did not round-trip"))return false;
          Current=Phase.Ready;return true;
       }catch(Exception e)when(e is ArgumentException or InvalidOperationException){Freeze(e.GetType().Name);return false;}
       finally{inside=false;}
    }

    bool WriteExact(World w,CharacterId actor,string stamp,string failure)
    {
       w.SaveFields.SetString(actor,CharacterSaveRecord.Stats,Key,stamp);
       var observed=w.SaveFields.String(actor,CharacterSaveRecord.Stats,Key);
       if(Current==Phase.Frozen)return false;
       if(!string.Equals(observed,stamp,StringComparison.Ordinal)){Freeze(failure);return false;}
       return true;
    }

    // Missing files, empty inventories or an unseen shop do not authorize bootstrap.
    // The host may enroll once only with separate evidence of a deliberately fresh world.
    internal bool TryEnrollVirgin(World w,State genesis,bool separatelyVerifiedFreshEnrollment)
    {
       if(inside||!separatelyVerifiedFreshEnrollment||didRead||invalid||Current!=Phase.WaitingForNative||
          !Anchor(w,out var actor)||body is not null||snapshot is not null||genesis.Revision!=0)return false;
       inside=true;
       try{
          if(w.SaveFields.String(actor,CharacterSaveRecord.Stats,Key) is not null||Current==Phase.Frozen)return false;
          if(!IsState(genesis)||Current==Phase.Frozen)return false;
          var b=JsonSerializer.SerializeToUtf8Bytes(genesis,Options);
          if(CustodySaveFence.Commit(lineage,0,b) is not {} stamp)return false;
          if(!WriteExact(w,actor,stamp,"native virgin stamp did not round-trip"))return false;
          snapshot=genesis;System.Threading.Volatile.Write(ref body,b);Current=Phase.Ready;return true;
       }catch(Exception e)when(e is JsonException or ArgumentException or InvalidOperationException or InvalidDataException){Freeze(e.GetType().Name);return false;}
       finally{inside=false;}
    }

    internal bool TryApply(World w,long expectedRevision,State next,Func<ApplyResult> applyNativeAndVerify)
    {
       if(!TryBind(w)||!Anchor(w,out var actor)||snapshot is not {} prior||body is not {} priorBytes||
          prior.Revision!=expectedRevision||prior.Revision==long.MaxValue||next.Revision!=prior.Revision+1)return false;
       inside=true;
       try{
          if(!IsState(next)||Current==Phase.Frozen)return false;
          var encoded=JsonSerializer.SerializeToUtf8Bytes(next,Options);
          if(CustodySaveFence.Commit(lineage,next.Revision,encoded) is not {} commit||
             CustodySaveFence.InFlight(lineage,next.Revision) is not {} hold)return false;
          // Establish quarantine before mutating stock/purses. Any partial mutation,
          // exception, stale sidecar or unexpected save snapshot then fails closed on reload.
          if(!WriteExact(w,actor,hold,"native hold did not round-trip"))return false;
          var result=applyNativeAndVerify();
          if(Current==Phase.Frozen)return false;
          if(!string.Equals(w.SaveFields.String(actor,CharacterSaveRecord.Stats,Key),hold,StringComparison.Ordinal)){
             Freeze("native hold changed during custody callback");return false;
          }
          if(Current==Phase.Frozen)return false;
          switch(result){
             case ApplyResult.Committed:
                if(!WriteExact(w,actor,commit,"native commit did not round-trip"))return false;
                snapshot=next;System.Threading.Volatile.Write(ref body,encoded);
                return true;
             case ApplyResult.Unchanged:
                Freeze("operation reported unchanged but rollback is not independently attested");
                return false;
             default:
                Freeze();return false;
          }
       }catch(Exception e){Freeze(e.GetType().Name);return false;}
       finally{inside=false;}
    }
}
