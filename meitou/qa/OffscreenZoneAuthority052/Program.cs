using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Security.Cryptography;

if (args.Length != 1) throw new ArgumentException("Supply an exact installed Meitou.Simulation.dll");
using var file = File.OpenRead(args[0]);
Console.WriteLine($"DLL SHA256 {Convert.ToHexString(SHA256.HashData(file))}");
file.Position = 0;
using var image = new PEReader(file);
var md = image.GetMetadataReader();
Dictionary<string,MethodAttributes> Methods(string type)
{
    var t = md.TypeDefinitions.Select(md.GetTypeDefinition).Single(x => md.GetString(x.Name) == type);
    return t.GetMethods().Select(md.GetMethodDefinition).GroupBy(x => md.GetString(x.Name))
        .ToDictionary(g => g.Key, g => g.Any(x => (x.Attributes & MethodAttributes.MemberAccessMask) == MethodAttributes.Public) ? MethodAttributes.Public : g.First().Attributes & MethodAttributes.MemberAccessMask);
}
void Check(Dictionary<string,MethodAttributes> m,string key,bool expected)
{
    bool actual=m.GetValueOrDefault(key)==MethodAttributes.Public;
    if(actual!=expected || !m.ContainsKey(key)) throw new InvalidOperationException($"unexpected {key}: {m.GetValueOrDefault(key)}");
    Console.WriteLine($"PASS {key} {m[key]}");
}
var population=Methods("PopulationSystem");
foreach(var key in new[]{"Ask","AskCoverage","AskTownZones","RefreshLoaded","PublishZones","StepZones","RefreshZones"}) Check(population,key,false);
foreach(var key in new[]{"get_ActiveZones","get_LayoutZones","get_ZoneGate","set_ZoneGate","HoldTown","Inputs"}) Check(population,key,true);
Console.WriteLine("PUBLIC PopulationSystem members: "+string.Join(", ",population.Where(x=>x.Value==MethodAttributes.Public).Select(x=>x.Key).Order()));
var world=Methods("World");
foreach(var key in new[]{"get_ActiveZones","set_ActiveZones","get_RequestedZones","set_RequestedZones","get_LoadedZones","set_LoadedZones"}) Check(world,key,true);
var production=Methods("ProductionSystem");
foreach(var key in new[]{"TownMachines","TownWorkers","Live","WateredFarAway","StepFarm"}) Check(production,key,false);
foreach(var key in new[]{"get_UnloadedProduction","set_UnloadedProduction"}) Check(production,key,true);
Console.WriteLine("PASS metadata visibility; not runtime scheduling authority proof");
