using System;
using System.Buffers.Binary;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Reflection;
using Meitou.Data.Save;
using Meitou.Data.World;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Factions;
using Meitou.Simulation.Saving;

namespace LivingEconomyBridge.Meitou;

// Saved formation coordinates belong to Anchor, not to the moving platoon's position.
// Persist that anchor alongside a specifically authorized one-shot freight order.
internal readonly record struct FreightFormation(ulong Carrier,Vector2 Anchor,Vector2 SavedLeader)
{
    internal bool IsSane => Carrier!=0 &&
        float.IsFinite(Anchor.X) && float.IsFinite(Anchor.Y) &&
        float.IsFinite(SavedLeader.X) && float.IsFinite(SavedLeader.Y) &&
        WorldLayout.ZoneOf(Anchor.X,Anchor.Y).IsInsideGrid &&
        Vector2.DistanceSquared(Anchor,SavedLeader)<=10000;

    internal bool Describes(ulong carrier,Vector2 savedLeader)=>
        IsSane && Carrier==carrier && float.IsFinite(savedLeader.X) && float.IsFinite(savedLeader.Y) &&
        Vector2.DistanceSquared(SavedLeader,savedLeader)<=1;

    internal static void Write(Stream s,FreightFormation? frame)
    {
        if(frame is not {} f || !f.IsSane){s.WriteByte(0);return;}
        s.WriteByte(1);
        Span<byte> raw=stackalloc byte[24];
        BinaryPrimitives.WriteUInt64LittleEndian(raw,f.Carrier);
        BinaryPrimitives.WriteSingleLittleEndian(raw[8..],f.Anchor.X);
        BinaryPrimitives.WriteSingleLittleEndian(raw[12..],f.Anchor.Y);
        BinaryPrimitives.WriteSingleLittleEndian(raw[16..],f.SavedLeader.X);
        BinaryPrimitives.WriteSingleLittleEndian(raw[20..],f.SavedLeader.Y);
        s.Write(raw);
    }

    internal static FreightFormation? Read(Stream s)
    {
        if(s.ReadByte()!=1)return null;
        Span<byte> raw=stackalloc byte[24];
        if(s.ReadAtLeast(raw,raw.Length,throwOnEndOfStream:false)!=raw.Length || s.ReadByte()!=-1)return null;
        var f=new FreightFormation(BinaryPrimitives.ReadUInt64LittleEndian(raw),
           new(BinaryPrimitives.ReadSingleLittleEndian(raw[8..]),BinaryPrimitives.ReadSingleLittleEndian(raw[12..])),
           new(BinaryPrimitives.ReadSingleLittleEndian(raw[16..]),BinaryPrimitives.ReadSingleLittleEndian(raw[20..])));
        return f.IsSane?f:null;
    }
}

internal sealed class FreightFormation036(ScopedProcurementOrder order,string tag,Action<string> log)
    : ITickSystem,IWorldReady,IModSaveData
{
    const string Owner="living-economy-bridge";
    static readonly MethodInfo? ForSaved=typeof(LastingIds).GetMethod("ForSaved",BindingFlags.Instance|BindingFlags.NonPublic,
        null,[typeof(SaveCharacter)],null);
    FreightFormation? pending;
    FreightFormation? captured;
    bool enabled;

    public void Read(Stream stream)=>pending=FreightFormation.Read(stream);
    public void Write(Stream stream)=>FreightFormation.Write(stream,captured??pending);

    public void Ready(World world,bool fromSave)
    {
        enabled=fromSave && world.Settings.Server is null && world.Players.Seats.Count==1 &&
            string.Equals(world.Start.SaveFolder,order.SaveFolder,OperatingSystem.IsWindows()?StringComparison.OrdinalIgnoreCase:StringComparison.Ordinal);
        Consider(world);
    }

    public void SlowWorld(World world)=>Consider(world);

    void Consider(World world)
    {
        if(!enabled)return;
        var p=world.Platoons.FindByTag(Owner,tag);
        if(p is null || p.HoldOwner!=Owner || order.OffscreenApproach is not {} target || p.Faction!=target.Faction)
        {captured=null;return;}
        if(p.State==PlatoonState.Loaded){captured=null;pending=null;return;}
        if(p.State!=PlatoonState.Unloaded || p.Pinned || p.Saved is not {} saved ||
            saved.Source.Record.Bools.GetValueOrDefault(SavedPlatoon.GuestKey) ||
            ForSaved?.ReturnType!=typeof(LastingId))return;
        if(pending is null && captured is not null)return;
        var members=saved.Members.Where(x=>!x.Gone && !x.Dead && ForSaved!.Invoke(world.LastingIds,[x.Source]) is LastingId id
               && id.Value==order.StableCarrier).Take(2).ToArray();
        if(members is not [{ } m] || !(m.Cold is null?m.Source.IsLeader:m.Leader))return;
        var at=m.Position??m.Source.Position;
        var pose=new Vector2(at.X,at.Z);
        if(pending is {} anchor)
        {
            pending=null;
            if(anchor.Describes(order.StableCarrier,pose))
            {
                saved.Anchor=anchor.Anchor;
                captured=anchor;
                log("Freight formation checkpoint accepted before native activation.");
                return;
            }
            log("Freight formation checkpoint rejected; no position was changed.");
        }

        // Initial native saves already carry fresh members; never infer an old displaced anchor.
        var observed=new FreightFormation(order.StableCarrier,saved.Anchor,pose);
        if(observed.IsSane)captured=observed;
    }
}
