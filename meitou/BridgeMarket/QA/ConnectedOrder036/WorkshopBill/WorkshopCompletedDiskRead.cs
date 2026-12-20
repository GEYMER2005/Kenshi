using System;
using System.Linq;
using Meitou.Data.Fcs;
using Meitou.Data.Save;
var s=SaveGame.Load(args[0]);
var matches=s.Zones.Values.Where(z=>z.BuildingList is not null).SelectMany(z=>z.BuildingList!.Instances
   .Where(b=>b.Id=="1-zone17.36-INGAME"&&b.Target=="65084-Moisture Farming.mod").Select(b=>(z,b))).ToArray();
if(matches is not [{ } one]){Console.WriteLine($"WORKSHOP_DISK exactBuildings={matches.Length}");return 2;}
var states=one.z.File.Records.Where(x=>one.b.States.Contains(x.StringId)).ToArray();
foreach(var state in states.Where(x=>x.RecordType==FcsRecordType.GamestateBuilding)){
 Console.WriteLine("WORKSHOP_DISK state exact=True bools="+string.Join(",",state.Bools.Select(x=>x.Key+"="+x.Value))+" numbers="+string.Join(",",state.Floats.Select(x=>x.Key+"="+x.Value))+ " ints="+string.Join(",",state.Ints.Select(x=>x.Key+"="+x.Value)));
}
return 0;
