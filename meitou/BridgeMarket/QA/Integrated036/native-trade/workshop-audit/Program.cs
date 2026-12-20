using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using System.Text.RegularExpressions;
using Meitou.Data.Fcs;
var client=Path.GetFullPath(args[0]);var workshop=Path.GetFullPath(args[1]);
AssemblyLoadContext.Default.Resolving += (ctx,n)=> {var d=Path.Combine(client,n.Name+".dll");return File.Exists(d)?ctx.LoadFromAssemblyPath(d):null;};
ReadSelected(workshop);
[MethodImpl(MethodImplOptions.NoInlining)]
static void ReadSelected(string workshop)
{
    var scanned=new Dictionary<string,FcsRecord[]>();
    var relevant=new Regex("shop|money|vendor|wage|spawn|restock|visit|stock|trade|caravan|patrol|squad|chance|buy|sell|package|raid|inventory|counter|goods|transfer|moveunits|addsystem|getmethod",RegexOptions.IgnoreCase);
    foreach(var key in new[]{"1581929438","1616010664","1632040410","3341282225","3844431026","3845651150","775181254","807268729"})
    {
        var path=Path.Combine(workshop,key);
        foreach(var file in Directory.GetFiles(path,"*.mod",SearchOption.TopDirectoryOnly))
        {
            var f=FcsReader.ReadFile(file);
            scanned[Path.GetFileName(file)]=f.Records.ToArray();
            Console.WriteLine($"{key} {Path.GetFileName(file)}: {f.Records.Count} records; types="+string.Join(", ",f.Records.GroupBy(a=>a.RecordType).OrderByDescending(a=>a.Count()).Take(12).Select(a=>$"{a.Key}:{a.Count()}")));
            foreach(var group in f.Records.SelectMany(a=>a.Bools.Keys.Concat(a.Ints.Keys).Concat(a.Floats.Keys)
                .Concat(a.Strings.Keys).Concat(a.References.Keys).Where(x=>relevant.IsMatch(x)).Distinct()).GroupBy(x=>x)
                .OrderByDescending(x=>x.Count()).ThenBy(x=>x.Key,StringComparer.Ordinal).Take(20))
                Console.WriteLine($"  {group.Key} ({group.Count()})");
        }
        foreach(var file in Directory.GetFiles(path,"*.dll",SearchOption.AllDirectories).Take(8))
        {
            using var stream=File.OpenRead(file);using var pe=new PEReader(stream);
            if(!pe.HasMetadata)continue;
            var m=pe.GetMetadataReader();
            var members=m.MemberReferences.Select(h=>m.GetString(m.GetMemberReference(h).Name))
                .Where(x=>relevant.IsMatch(x)).Distinct().OrderBy(x=>x,StringComparer.Ordinal).Take(25);
            var types=m.TypeDefinitions.Select(h=>m.GetString(m.GetTypeDefinition(h).Name))
                .Where(x=>relevant.IsMatch(x)).Distinct().OrderBy(x=>x,StringComparer.Ordinal).Take(15);
            Console.WriteLine($"  DLL {Path.GetFileName(file)} types=[{string.Join(", ",types)}]; ref=[{string.Join(", ",members)}]");
        }
    }
    string[] watched=["wages","shopping","vendor money","vendors fill total amount","vendors refresh time","homeless spawns","AI packages"];
    bool Has(FcsRecord a,string field)=>a.Bools.ContainsKey(field)||a.Ints.ContainsKey(field)||a.Floats.ContainsKey(field)||
        a.Strings.ContainsKey(field)||a.References.ContainsKey(field);
    string[] names=scanned.Keys.OrderBy(x=>x,StringComparer.Ordinal).ToArray();
    for(int i=0;i<names.Length;i++)
    for(int k=i+1;k<names.Length;k++)
    {
        var a=scanned[names[i]].Where(x=>x.StringId.Length>0).GroupBy(x=>x.StringId,StringComparer.Ordinal)
            .ToDictionary(g=>g.Key,g=>g.Last(),StringComparer.Ordinal);
        var b=scanned[names[k]].Where(x=>x.StringId.Length>0).GroupBy(x=>x.StringId,StringComparer.Ordinal)
            .ToDictionary(g=>g.Key,g=>g.Last(),StringComparer.Ordinal);
        var overlap=a.Keys.Intersect(b.Keys,StringComparer.Ordinal).ToArray();
        if(overlap.Length==0)continue;
        var shared=watched.Select(field=>$"{field}:{overlap.Count(key=>Has(a[key],field)&&Has(b[key],field))}").Where(x=>!x.EndsWith(":0")).ToArray();
        if(shared.Length!=0)Console.WriteLine($"OVERLAP {names[i]} / {names[k]} records={overlap.Length} fields=[{string.Join(", ",shared)}]");
    }
}
