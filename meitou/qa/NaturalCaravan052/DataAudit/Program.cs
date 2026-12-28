using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using Meitou.Data.Fcs;
var client=Path.GetFullPath(args[0]);var data=Path.GetFullPath(args[1]);
AssemblyLoadContext.Default.Resolving+=(ctx,n)=>{var file=Path.Combine(client,n.Name+".dll");return File.Exists(file)?ctx.LoadFromAssemblyPath(file):null;};
ReadVanilla(data);
[MethodImpl(MethodImplOptions.NoInlining)]
static void ReadVanilla(string data)
{
    var files=new[]{"gamedata.base","Newwworld.mod","Dialogue.mod","rebirth.mod"};
    var records=files.SelectMany(name=>FcsReader.ReadFile(Path.Combine(data,name)).Records.Select(r=>(File:name,Record:r))).ToArray();
    var by=records.GroupBy(x=>x.Record.StringId).ToDictionary(x=>x.Key,x=>x.ToArray(),StringComparer.Ordinal);
    foreach(string id in new[]{"1088-gamedata.base","1083-gamedata.base","18000-gamedata.base","42097-rebirth.mod"})
        foreach(var row in by.GetValueOrDefault(id)??[])
            Console.WriteLine($"Faction provenance | {row.File} | {row.Record.StringId} | {row.Record.Name}");
    foreach(var holder in records)
    foreach(var key in holder.Record.References.Keys.Where(k=>k=="homeless spawns" || k=="roaming squads"))
    foreach(var link in holder.Record.References[key])
    {
        if(link.Value0<=0||!by.TryGetValue(link.TargetStringId,out var variants)) continue;
        var templates=variants.Where(x=>x.Record.RecordType==FcsRecordType.SquadTemplate).ToArray();
        if (templates.Length==0 || !templates.Any(x=>x.Record.Bools.GetValueOrDefault("is trader")||
            (x.Record.References.GetValueOrDefault("vendors")?.Count??0)>0)) continue;
        Console.WriteLine($"{holder.File}|{holder.Record.RecordType}|{holder.Record.Name}|{holder.Record.StringId}|{key}|{link.Value0}|{link.Value1}|{link.Value2}|"+
            string.Join(";",templates.Select(x=>$"{x.File}:{x.Record.StringId}:{x.Record.Name}:"+
                $"flag={x.Record.Bools.GetValueOrDefault("is trader")}:vendors={x.Record.References.GetValueOrDefault("vendors")?.Count??0}:"+
                $"faction={string.Join(",",x.Record.References.GetValueOrDefault("faction")?.Select(q=>q.TargetStringId)??[])}")));
    }
}
