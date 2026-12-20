using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using Meitou.Data.Fcs;
using Meitou.Data.Save;
AssemblyLoadContext.Default.Resolving += (ctx,n)=> {var d=Path.Combine(args[0],n.Name+".dll");return File.Exists(d)?ctx.LoadFromAssemblyPath(d):null;};
Read(args.Skip(1).ToArray());
[MethodImpl(MethodImplOptions.NoInlining)]
static void Read(string[] folders)
{
 const string site="2-zone18.35-INGAME", building="5351-furniture_otto.mod", item="1914-gamedata.base", owner="11624-Dialogue (10).mod";
 string[]? previous=null;
 for(int index=0;index<folders.Length;index++)
 {
   var save=SaveGame.Load(folders[index]);
   if(save.RejectedFiles.Count>0)throw new InvalidDataException("native parser rejected part of the save");
   var candidates=save.Zones.Values.Where(z=>z.BuildingList?.Instances.Any(i=>i.Id==site&&i.Target==building)==true).ToArray();
   if(candidates.Length!=1)throw new InvalidDataException("ambiguous depot placement");
   var zone=candidates[0];
   var entry=zone.BuildingList!.Instances.Single(i=>i.Id==site&&i.Target==building);
   var all=zone.File.Records.Where(x=>entry.States.Contains(x.StringId)).ToArray();
   var dangling=entry.States.Distinct().Count()-all.Select(x=>x.StringId).Distinct().Count();
   var owners=all.Where(x=>x.RecordType==FcsRecordType.GamestateBuilding&&
       x.Strings.GetValueOrDefault("owner faction ID")==owner).ToArray();
   if(dangling!=0||owners.Length!=1)throw new InvalidDataException("depot owner or state link unresolved");
   var inv=all.Where(x=>x.RecordType==FcsRecordType.InventoryState).ToArray();
   var units=inv.SelectMany(z=>SaveInventory.Read(zone.File,z)).ToArray();
   var qty=units.Where(z=>z.BaseId==item).Sum(z=>(long)z.Quantity);
   if(index==0){
      if(inv.Length!=1||qty!=2||units.Any(z=>z.BaseId!=item))throw new InvalidDataException("missing positive baseline attestation");
      previous=inv.Select(x=>x.StringId).ToArray();
      Console.WriteLine($"NATIVE_DEPOT_PRE exactQty={qty} inventoryState={string.Join(",",previous)} buyerCats={save.Camera.PlayerMoney}");
   } else {
      bool priorRecordPresent=zone.File.Records.Any(x=>previous!.Contains(x.StringId));
      bool priorLinkPresent=entry.States.Any(x=>previous!.Contains(x));
      bool exact=inv.Length==0&&!priorRecordPresent&&!priorLinkPresent;
      Console.WriteLine($"NATIVE_DEPOT_POST phase={index} persistedEmpty={exact} linkedInv={inv.Length} oldRecord={priorRecordPresent} oldLink={priorLinkPresent} sameOwner=True buyerCats={save.Camera.PlayerMoney}");
   }
 }
}
