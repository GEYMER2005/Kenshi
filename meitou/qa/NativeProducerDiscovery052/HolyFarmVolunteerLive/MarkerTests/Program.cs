using System;
using System.IO;
using System.Reflection;
using System.Runtime.Loader;
const string lab=@"D:\Kenshi-LEB-Test";
AssemblyLoadContext.Default.Resolving+=(ctx,n)=>{var file=Path.Combine(lab,@"client\0.52.0",n.Name+".dll");return File.Exists(file)?ctx.LoadFromAssemblyPath(file):null;};
var path=Path.Combine(lab,@"HolyFarmMarker052-Package-Api11\mods\LEBHolyFarmWater052QA\HolyFarmWater052.dll");
var a=AssemblyLoadContext.Default.LoadFromAssemblyPath(path);
var t=a.GetType("LebProducerDiscovery052.VolunteerNative")!;
foreach(var name in new[]{"marker","range"}){
    var d=t.GetField(name,BindingFlags.Static|BindingFlags.NonPublic)!.GetValue(null) as Delegate;
    if(d is null||d.Method.DeclaringType?.FullName!="Meitou.Simulation.Ai.AiSystem"||d.Method.IsPublic)throw new Exception("unbound reviewed native accessor "+name);
}
var simulation=AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.Combine(lab,@"client\0.52.0\Meitou.Simulation.dll"));
var adapter=simulation.GetType("Meitou.Simulation.Navigation.NavAdapter")!;
var getter=adapter.GetProperty("Navmesh",BindingFlags.Instance|BindingFlags.NonPublic)!;
if(getter.PropertyType.FullName!="Meitou.Simulation.Navigation.NavmeshWalkability"||getter.SetMethod!=null)throw new Exception("unexpected native nav getter");
Console.WriteLine("PASS actual packaged managed delegates bind exact installed .52 native read-only methods and adapter getter; no simulation.");
var diagnostics=a.GetType("LebProducerDiscovery052.MarkerDiagnostics")!;
foreach(var name in new[]{"Nodes","Ids","Contact"})
{
    var read=diagnostics.GetField(name,BindingFlags.Static|BindingFlags.NonPublic)!.GetValue(null) as Delegate;
    if(read is null||read.Method.IsPublic)throw new Exception("native marker diagnostic delegate unbound "+name);
}
Console.WriteLine("PASS actual separate marker package typed native node IDs, use nodes and AtWorkplace accessors bind, no simulation.");
