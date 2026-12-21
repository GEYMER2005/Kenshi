using System;
using System.Collections.Generic;
using System.Linq;
using Meitou.Simulation;
using Meitou.Simulation.Items;
using Meitou.Simulation.Production;

namespace LivingEconomyBridge.ConnectedOrder;

/// Resolves only an existing physical storage root, never seeds or mounts one.
/// Candidate callers still own operation-specific authorization and custody.
internal static class PhysicalDepotRead
{
    internal enum Status { UnknownSite, UnknownMachine, MisboundMachine, Alias, Exact }
    internal sealed record Observed(Status State,Inventory? Grid=null);

    internal static Observed Read(World w,string exactSite,int exactOwner,IReadOnlySet<Inventory> excluded)
    {
        if(w is null||string.IsNullOrWhiteSpace(exactSite)||exactOwner<0||excluded is null||
           w.Buildings.Find(exactSite) is not {Complete:true,Destroyed:false,Stowed:false} site||
           site.Owner!=exactOwner||string.IsNullOrWhiteSpace(site.Record)||
           w.ActiveZones?.Contains(site.Zone)!=true||w.LoadedZones?.Contains(site.Zone)!=true)
            return new(Status.UnknownSite);

        if(w.Machines.Find(exactSite) is not {} native)
            return new(Status.UnknownMachine);

        if(!string.Equals(native.Site,exactSite,StringComparison.Ordinal)||
           !string.Equals(native.Data.Id,site.Record,StringComparison.Ordinal)||
           !native.Data.IsStorage||native.Data.IsProducer||native.Data.Farm is not null||native.ShopStock||
           native.Storage is not {} root)
            return new(Status.MisboundMachine);

        // Object identity, not equivalent SKU, quantities or an inventory equality override.
        foreach(var forbidden in excluded)
            if(ReferenceEquals(root,forbidden))return new(Status.Alias);

        return new(Status.Exact,root);
    }
}
