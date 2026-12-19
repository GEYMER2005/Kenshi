using System;
using System.IO;
using System.Linq;
using System.Numerics;
using Meitou.Data.Save;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Factions;
using Meitou.Simulation.Saving;

namespace LivingEconomyBridge.Market;

// Controlled recovery of this existing QA checkpoint, never a guess at an older world.
internal sealed class AnchorProof(Action<string> log,string path,string origin,ulong leader) : ITickSystem
{
    const string Owner="bridge-carrier-qa", Tag="water-test", Water="1914-gamedata.base";
    bool done;
    internal static void Register(ModContext c)
    {
        if(NativeShopScope.Normalize(Environment.GetEnvironmentVariable("BRIDGE_QA_CARRIER_SAVE")) is not {} p ||
           NativeShopScope.Normalize(Environment.GetEnvironmentVariable("BRIDGE_QA_ANCHOR_ORIGIN")) is not {} basePath ||
           !ulong.TryParse(Environment.GetEnvironmentVariable("BRIDGE_QA_CARRIER_EXPECT"),out ulong who)) return;
        c.AddSystem("carrier-anchor-qa",_=>new AnchorProof(c.Log,p,basePath,who),SystemAnchor.End);
    }

    static SavePlatoon? Tagged(SaveGame g)=>g.Platoons.SingleOrDefault(p=>
      p.Record.Strings.TryGetValue("meitou mod tag "+Owner,out string? tag) && tag==Tag &&
      p.Record.Strings.TryGetValue("meitou mod hold",out string? own) && own==Owner);
    static SaveCharacter? Leader(SaveGame g,SavePlatoon p,ulong id)
    {
        var match=SaveLastingIds.Read(g.LastingIds)?.Entries.Where(x=>x.Id==id).Take(2).ToArray();
        if(match is not [{ } m])return null;
        return p.Characters.SingleOrDefault(x=>x.Handle==m.Hand && x.RecordId==m.Record && x.IsLeader);
    }
    static long Cargo(SaveCharacter? c)=>c?.Inventory is {} inv && c.Platoon.File is {} f ?
        SaveInventory.Read(f,inv).Where(x=>x.BaseId==Water).Sum(x=>(long)x.Quantity):0;
    static Vector2 Flat(Vector3 pos)=>new(pos.X,pos.Z);
    static bool Finite(Vector2 p)=>float.IsFinite(p.X)&&float.IsFinite(p.Y);

    public void SlowWorld(World w)
    {
        if(done || w.Tick<1 || w.Settings.Server is not null || w.Players.Seats.Count!=1 ||
            !string.Equals(NativeShopScope.Normalize(w.Start.SaveFolder),path,StringComparison.OrdinalIgnoreCase))return;
        if(w.Platoons.FindByTag(Owner,Tag) is not {State:PlatoonState.Unloaded,Pinned:false,HoldOwner:Owner,Saved:{} saved})return;
        done=true;
        var a=SaveGame.Load(origin);
        var b=SaveGame.Load(path);
        var first=Tagged(a);var late=Tagged(b);
        var lc=first is null?null:Leader(a,first,leader);
        var rc=late is null?null:Leader(b,late,leader);
        if(first is null || late is null || lc is null || rc is null || first.Name!=late.Name || late.Name!=saved.Name ||
           first.SquadTemplate!=late.SquadTemplate || first.FactionId!=late.FactionId ||
           first.Characters.Count!=late.Characters.Count || first.Characters.Count==0 ||
           first.Record.Vector3S.ContainsKey(SavedPlatoon.GuestAnchorKey) || late.Record.Vector3S.ContainsKey(SavedPlatoon.GuestAnchorKey) ||
           !first.Record.Vector3S.TryGetValue("meitou mod goal",out var aGoal) || !late.Record.Vector3S.TryGetValue("meitou mod goal",out var bGoal) || aGoal!=bGoal ||
           Cargo(lc)!=1 || Cargo(rc)!=1 ||
           !first.Characters.All(x=>late.Characters.Count(y=>y.Handle==x.Handle && y.RecordId==x.RecordId && y.Position==x.Position)==1))
        { log("QA_ANCHOR_REFUSED: source and checkpoint do not prove the same anchored formation."); return; }
        var trueAnchor=Flat(first.Position);var lateAnchor=Flat(late.Position);
        if(!Finite(trueAnchor) || !Finite(lateAnchor) || Vector2.Distance(trueAnchor,Flat(lc.Position))>100 ||
           Vector2.Distance(trueAnchor,lateAnchor)<1000 || Vector2.Distance(saved.Anchor,lateAnchor)>1)
        { log("QA_ANCHOR_REFUSED: untrusted anchor approximation."); return; }
        var before=saved.Anchor;
        saved.Anchor=trueAnchor;
        log(FormattableString.Invariant($"QA_ANCHOR_RESTORED tick={w.Tick} stable={leader} old={before} provenance={trueAnchor} checkpoint={lateAnchor} stagedMembers={first.Characters.Count} nativePositionsUntouched=true"));
    }
}
