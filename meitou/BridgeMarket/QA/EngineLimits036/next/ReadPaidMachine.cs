using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.Loader;
using System.Text.Json;
using Meitou.Data.Fcs;
using Meitou.Data.Save;

static class Program
{
    static int Main(string[] a)
    {
        if(a.Length != 3 || !Directory.Exists(a[0]) || !Directory.Exists(a[1])) return 2;
        AssemblyLoadContext.Default.Resolving += (ctx, name) =>
        {
            string dll = Path.Combine(a[0],name.Name+".dll");
            return File.Exists(dll)?ctx.LoadFromAssemblyPath(dll):null;
        };
        return Read(a[1],a[2]);
    }
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    static int Read(string folder,string key)
    {
        var g=SaveGame.Load(folder);
        var matches=g.Zones.Values.Where(zone => zone.BuildingList is not null)
          .SelectMany(zone=>zone.BuildingList!.Instances.Where(i=>i.Id==key).Select(i=>(zone,i))).ToArray();
        if(matches.Length!=1){Console.WriteLine($"instance count = {matches.Length}");return 3;}
        var (z,b)=matches[0];
        var state=z.File.Records.Single(r=>r.RecordType==FcsRecordType.GamestateBuilding && r.StringId==key+"-S23");
        var byId=z.File.Records.GroupBy(r=>r.StringId).ToDictionary(x=>x.Key,x=>x.ToArray(),StringComparer.Ordinal);
        var stocks=b.States.Select((h,index)=>(h,index,records:byId.GetValueOrDefault(h)??[]))
          .SelectMany(x=>x.records.Where(r=>r.RecordType==FcsRecordType.InventoryState)
             .Select(r=>new{x.h,x.index,items=SaveInventory.Read(z.File,r).Select(i=>new{i.BaseId,i.Quantity,i.Section}).ToArray()})).ToArray();
        Console.WriteLine(JsonSerializer.Serialize(new{site=key,owner=state.Strings.GetValueOrDefault("owner faction ID"),
          townBuilt=state.Bools.GetValueOrDefault("meitou town built"),townSite=state.Strings.GetValueOrDefault("meitou town site"),stateId=state.StringId,productionAmount=state.Floats.GetValueOrDefault("production amount"),stocks}));
        return 0;
    }
}
