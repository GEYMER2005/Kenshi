using System.Linq;
namespace LivingEconomyBridge.Qa;

/// Isolated Hand-only QA state machine. No resolver, write, save registration,
/// authority over restock, or stable-ID fallback. Its host must attest all inputs
/// from the original loaded archive at hydration and from serial native facts.
internal sealed class QaArchivedSellerLease
{
    internal enum Stage { Unknown, Bound, Lost }
    internal readonly record struct Hand(int A,int B,int C,int D,int E);
    internal sealed record License(string Counter,string Owner,string Template,string SellerRecord,Hand Hand,
        string ExactSave,string CharacterSourceFile,string ArchiveManifestSha);
    internal sealed record Archive(License Scope,object VerifiedManifest, bool FullManifest, bool UniqueRow,
        bool ExactOriginalLeader, bool SourceFilenameAttested);
    internal sealed record Observation(License Scope,object World,object Squad,object Shop,object Home,
        object Cold,object Save,object Source,long ActorSlot,long ActorGeneration,ulong NativeStable,
        bool ExactSoloLoadedWorld,bool CompleteUniqueLiveHand,bool SameNativeHomeOwnerTemplateAndLeader,
        bool OriginalHydration,bool AliveAndActive);
    readonly License expected;
    object? manifest;
    Observation? bound;
    internal Stage State {get; private set;}
    internal QaArchivedSellerLease(License license) =>expected=license;
    static bool Key(string? x)=>x is {Length:>0 and <=2048}&&x==x.Trim()&&!x.Any(char.IsControl);
    static bool Sha(string? x)=>x is {Length:64}&&x.All(c=>c is >= '0' and <= '9' or >= 'A' and <= 'F');
    bool LicenceReady()=>Key(expected.Counter)&&Key(expected.Owner)&&Key(expected.Template)&&Key(expected.SellerRecord)&&
        expected.Hand!=default&&Key(expected.ExactSave)&&Key(expected.CharacterSourceFile)&&Sha(expected.ArchiveManifestSha);
    static bool SameRef(object? x,object? y)=>x is not null&&y is not null&&ReferenceEquals(x,y);
    bool Valid(Archive? a,Observation? o)=>LicenceReady()&&
        a is {FullManifest:true,UniqueRow:true,ExactOriginalLeader:true,SourceFilenameAttested:true,VerifiedManifest:not null}&&
        a.Scope==expected&&o is {ExactSoloLoadedWorld:true,CompleteUniqueLiveHand:true,
        SameNativeHomeOwnerTemplateAndLeader:true,AliveAndActive:true,NativeStable:0,ActorSlot:>=0,ActorGeneration:>=0}&&
        o.Scope==expected&&o.World is not null&&o.Squad is not null&&o.Shop is not null&&o.Home is not null&&
        o.Cold is not null&&o.Save is not null&&o.Source is not null;
    static bool Same(Observation a,Observation b)=>a.ActorSlot==b.ActorSlot&&a.ActorGeneration==b.ActorGeneration&&
        SameRef(a.World,b.World)&&SameRef(a.Squad,b.Squad)&&SameRef(a.Shop,b.Shop)&&SameRef(a.Home,b.Home)&&
        SameRef(a.Cold,b.Cold)&&SameRef(a.Save,b.Save)&&SameRef(a.Source,b.Source);
    // Must run in one serial observation stream. Call with null on unavailable,
    // unloaded or ambiguous evidence. There is deliberately no Reset/Rebind.
    internal bool Observe(Archive? a,Observation? o)
    {
        if(State==Stage.Lost)return false;
        if(State==Stage.Unknown){
            if(!Valid(a,o)||o is not {OriginalHydration:true}||a is null)return false;
            manifest=a.VerifiedManifest;bound=o;State=Stage.Bound;
            return true;
        }
        if(!Valid(a,o)||a is null||o is null||bound is null||!SameRef(manifest,a.VerifiedManifest)||!Same(bound,o)){
            State=Stage.Lost;bound=null;manifest=null;
            return false;
        }
        return true;
    }
}
