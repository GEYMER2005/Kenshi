using System;
using System.IO;
using System.Reflection;
using System.Runtime.Loader;
const string lab=@"D:\Kenshi-LEB-Test";
AssemblyLoadContext.Default.Resolving+=(ctx,n)=>{var file=Path.Combine(lab,@"client\0.52.0",n.Name+".dll");return File.Exists(file)?ctx.LoadFromAssemblyPath(file):null;};
var path=Path.Combine(lab,@"HolyFarmProspective052-Package-Api11\mods\LEBHolyFarmProspective052QA\HolyFarmProspective052.dll");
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
foreach(var name in new[]{"nodes","ids","contact","deadEnd"}){
    var d=t.GetField(name,System.Reflection.BindingFlags.Static|System.Reflection.BindingFlags.NonPublic)!.GetValue(null) as Delegate;
    if(d is null||d.Method.IsPublic)throw new Exception("native marker/path accessor unbound "+name);
}
Console.WriteLine("PASS actual prospective packaged decoder/contact/dead-end accessors bind; no simulation.");
