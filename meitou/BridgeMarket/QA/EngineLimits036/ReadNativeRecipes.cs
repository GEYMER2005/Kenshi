using System;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using Meitou.Data;
using Meitou.Data.Gameplay.Construction;
var client=Path.GetFullPath(args[0]);var data=Path.GetFullPath(args[1]);
AssemblyLoadContext.Default.Resolving += (ctx,n)=> {var d=Path.Combine(client,n.Name+".dll");return File.Exists(d)?ctx.LoadFromAssemblyPath(d):null;};
Inspect(data);
[MethodImpl(MethodImplOptions.NoInlining)]
static void Inspect(string data)
{
 var order=new LoadOrder();
 foreach(var name in LoadOrder.BaseFiles)order.Entries.Add(new LoadOrderEntry(name,Path.Combine(data,name)));
 var db=GameDatabase.Load(order);
 string Name(string id)=>db.Find(id)?.Name??id;
 foreach(string id in new[]{"1924-gamedata.base","1509-gamedata.base","1863-gamedata.base","2116-gamedata.base","42167-gamedata.base","1944-gamedata.base"})
 {
  if(db.Find(id) is not {} building||MachineData.From(db,building) is not {} m)continue;
  var inputs=string.Join(",",m.Inputs.Select(x=>$"{Name(x.Item)}={x.Item}:cap{x.Capacity}:rate{x.Rate}"));
  var output=m.Output is {} o?$"{Name(o.Item)}={o.Item}:cap{o.Capacity}":"none";
  Console.WriteLine(FormattableString.Invariant($"{Name(id)} {id} unattended={m.Unattended} speed={m.Rate} power={m.PowerOutput} inputs={inputs} output={output}"));
 }
}
