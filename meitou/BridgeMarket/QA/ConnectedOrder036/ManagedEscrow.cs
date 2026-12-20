using System;
using System.IO;
using System.Linq;
using System.Threading;
using Meitou.Simulation;
using Meitou.Simulation.Items;
using Meitou.Simulation.Population;
using Meitou.Simulation.Production;

namespace LivingEconomyBridge.ConnectedOrder;

/// Only the automatic storage-selection part of escrow. Manual access, sale
/// receipts and custody tags remain separate. Register only for managed orders.
internal sealed class ManagedEscrow : IStorageFilter
{
    internal sealed record AllowedScope(string NativeSite,string VerifiedOwner,string SaveFolder);
    sealed record Protected(World World,string Site,string Owner,Machine Machine,Inventory Inventory);
    Protected[] active=[];

    static string? Normalize(string? path)
    {
        if(string.IsNullOrWhiteSpace(path)||!Path.IsPathFullyQualified(path))return null;
        try { return Path.TrimEndingDirectorySeparator(Path.GetFullPath(path)); }
        catch(ArgumentException) { return null; }
        catch(NotSupportedException) { return null; }
    }

    static bool ExactSave(World w,string path)
    {
        if(w.Settings.Server is not null||w.Players.Seats.Count!=1)return false;
        var normalized=Normalize(path);
        if(normalized is null)return false;
        return string.Equals(Normalize(w.Start.SaveFolder),normalized,
            OperatingSystem.IsWindows()?StringComparison.OrdinalIgnoreCase:StringComparison.Ordinal);
    }

    /// The caller has permission to use this exact native site for the business
    /// and calls from a serial phase, before it moves any item.
    internal bool TryProtect(World w,AllowedScope scope)
    {
        if(string.IsNullOrWhiteSpace(scope.NativeSite)||string.IsNullOrWhiteSpace(scope.VerifiedOwner)||
           !ExactSave(w,scope.SaveFolder)||w.SystemOf<PopulationSystem>()?.Data is not {} p||
           w.Buildings.Find(scope.NativeSite) is not {Complete:true,Destroyed:false} site||
           p.FactionId(site.Owner)!=scope.VerifiedOwner||w.ActiveZones?.Contains(site.Zone)!=true||
           w.Machines.Find(scope.NativeSite) is not {Data.IsStorage:true,Storage:{},ShopStock:false} machine||
           machine.Storage is not {} store)return false;
        if(w.Players.Seats.Any(s=>s.Held is {} held&&(ReferenceEquals(held.Grid,store)||
           held.From.Holder==ItemHolder.Site&&held.From.Site==site.Id)))return false;
        var before=Volatile.Read(ref active);
        if(before.Any(x=>ReferenceEquals(x.Inventory,store)||ReferenceEquals(x.World,w)&&x.Site==scope.NativeSite))return false;
        // Never escrow in a grid the native shop window can reconcile or refill.
        if(w.Squads.All.Where(x=>x.Shop is not null).Any(x=>ReferenceEquals(x.Shop!.Stock,store)||
           x.Shop.Containers.Any(key=>ReferenceEquals(w.Fixtures.Find(key)?.Contents,store))))return false;
        // Finder hooks do not revoke hauls the engine already assigned.
        if(w.Squads.All.SelectMany(x=>x.Members).Distinct().Any(id=>w.Characters.TryResolveNext(id,out var slot)&&
           w.Characters.Cold(slot)?.HaulSite==site.Id))return false;
        Volatile.Write(ref active,[.. before,new Protected(w,site.Id,scope.VerifiedOwner,machine,store)]);
        return true;
    }

    internal bool StillProtected(World w,string nativeSite)
    {
        var g=Volatile.Read(ref active).SingleOrDefault(x=>ReferenceEquals(x.World,w)&&x.Site==nativeSite);
        if(g is null||!ReferenceEquals(w.Machines.Find(nativeSite),g.Machine)||g.Machine.ShopStock||
          !ReferenceEquals(g.Machine.Storage,g.Inventory)||w.SystemOf<PopulationSystem>()?.Data is not {} p||
          w.Buildings.Find(nativeSite) is not {Complete:true,Destroyed:false} current||p.FactionId(current.Owner)!=g.Owner)return false;
        return !w.Squads.All.Where(x=>x.Shop is not null).Any(x=>ReferenceEquals(x.Shop!.Stock,g.Inventory)||
          x.Shop.Containers.Any(key=>ReferenceEquals(w.Fixtures.Find(key)?.Contents,g.Inventory)));
    }

    // Only on a native physically empty escrow after a verified case close.
    internal bool ReleaseEmpty(World w,string nativeSite)
    {
        var before=Volatile.Read(ref active);
        var g=before.SingleOrDefault(x=>ReferenceEquals(x.World,w)&&x.Site==nativeSite);
        if(g is null||!StillProtected(w,nativeSite)||g.Inventory.Items.Count!=0)return false;
        Volatile.Write(ref active,before.Where(x=>!ReferenceEquals(x,g)).ToArray());
        return true;
    }

    public bool Allows(World w,CharacterId who,string storage,StorageUse use,string? record)
    {
        // Pure read on parallel finder threads. If an engine instance changes,
        // responsibility returns to the controller's serial re-attestation, not
        // a blanket block on a new unrelated building reusing the same key.
        foreach(var g in Volatile.Read(ref active))
            if(ReferenceEquals(g.World,w)&&g.Site==storage&&ReferenceEquals(w.Machines.Find(storage),g.Machine)&&
               !g.Machine.ShopStock&&ReferenceEquals(g.Machine.Storage,g.Inventory)&&
               w.Buildings.Find(storage) is {Complete:true,Destroyed:false} current&&
               w.SystemOf<PopulationSystem>()?.Data is {} p&&p.FactionId(current.Owner)==g.Owner)return false;
        return true;
    }
    public void SlowWorld(World w) { }
}
