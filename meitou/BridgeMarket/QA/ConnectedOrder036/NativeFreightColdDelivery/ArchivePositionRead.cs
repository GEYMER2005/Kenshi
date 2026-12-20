using System;
using System.IO;
using System.Linq;
using System.Numerics;
using Meitou.Data.Save;
foreach(string path in args){
 var s=SaveGame.Load(path);
 var groups=s.Platoons.Where(p=>p.Record.Strings.TryGetValue("meitou mod hold",out var owner)&&owner=="living-economy-bridge")
    .Where(p=>p.File is not null).ToArray();
 Console.WriteLine($"ROAD_ARCHIVE_CHECK slot={Path.GetFileName(path)} heldCandidates={groups.Length}");
 foreach(var p in groups){
    foreach(var c in p.Characters){
       if(c.Inventory is not {} inv)continue;
       int count=SaveInventory.Read(p.File!,inv).Where(i=>i.BaseId=="12617-nodes_otto.mod").Sum(x=>x.Quantity);
       if(count!=2)continue;
       bool arrived=p.Record.Bools.TryGetValue("meitou mod arrived",out bool flag)&&flag;
       float gap=Vector2.Distance(new(p.Position.X,p.Position.Z),new(c.Position.X,c.Position.Z));
       Console.WriteLine(FormattableString.Invariant($"ROAD_ARCHIVE_MEMBER exactQty={count} nativeLeader={c.IsLeader} arrived={arrived} platoon={p.Position} member={c.Position} planarGap={gap:F1}"));
    }
 }
}
