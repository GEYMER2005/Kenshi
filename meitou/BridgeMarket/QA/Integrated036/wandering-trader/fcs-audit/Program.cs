using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using Meitou.Data.Fcs;
var client=Path.GetFullPath(args[0]);var workshop=Path.GetFullPath(args[1]);
AssemblyLoadContext.Default.Resolving += (ctx,n)=> {var d=Path.Combine(client,n.Name+".dll");return File.Exists(d)?ctx.LoadFromAssemblyPath(d):null;};
ReadSelected(workshop);
[MethodImpl(MethodImplOptions.NoInlining)]
static void ReadSelected(string workshop)
{
 foreach(var pair in new[]{("775181254","Faction Caravans.mod"),("807268729","Wandering Squads_Traders.mod")})
 {
  var mod=FcsReader.ReadFile(Path.Combine(workshop,pair.Item1,pair.Item2));
  var refs=mod.Records.SelectMany(x=>x.References.GetValueOrDefault("homeless spawns")??[]).Where(x=>x.Value0>=0)
      .Select(x=>x.TargetStringId).ToHashSet(StringComparer.Ordinal);
  foreach(var record in mod.Records.Where(x=>x.RecordType==FcsRecordType.SquadTemplate))
  {
   bool trader=record.Bools.GetValueOrDefault("is trader");
   int vendors=record.References.GetValueOrDefault("vendors")?.Count??0;
   bool roaming=refs.Contains(record.StringId);
   if(roaming&&(trader||vendors>0))
       Console.WriteLine($"{pair.Item1} | {record.StringId} | {record.Name} | biomeReference=True | traderFlag={trader} | vendorRefs={vendors} | approachesTowns={record.Bools.GetValueOrDefault("patrol approaches towns")}");
  }
  Console.WriteLine($"SOURCE {pair.Item1} own squad templates={mod.Records.Count(x=>x.RecordType==FcsRecordType.SquadTemplate)}, referencedByRoaming={mod.Records.Count(x=>x.RecordType==FcsRecordType.SquadTemplate&&refs.Contains(x.StringId))}");
 }
}
