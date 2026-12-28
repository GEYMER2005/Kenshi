using System;
using System.IO;
using System.Linq;
using Meitou.Data.Fcs;
using Meitou.Data.Save;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Population;

public sealed partial class NativeHolyFarm052
{
    // Do not call TownMachineSave.Restorer or Ensure, even on a failed live load.
    sealed class ColdArchive(Action<string> log,string slot,int expected):ITickSystem,IWorldReady
    {
        const string Key="24.25:2745-Newwworld-INGAME", Bare="2745-Newwworld-INGAME", Zone="24.25";
        bool enabled,closed;
        int? disk;
        long deadline;
        public void Ready(World w,bool fromSave)
        {
            enabled=fromSave&&string.Equals(w.Start.SaveFolder,slot,StringComparison.OrdinalIgnoreCase);
            deadline=w.Tick+6200;
        }
        void End(bool pass,string reason,int? live=null)
        {
            closed=true;
            log($"HOLY_FARM052_COLD_END pass={pass} field={Key} record={Wheat} expected={expected} disk={disk} live={live} writes=False reason={reason}");
        }
        public void SlowWorld(World w)
        {
            if(!enabled||closed||w.Settings.Server is not null||w.Players.Seats.Count!=1||
               !string.Equals(w.Start.SaveFolder,slot,StringComparison.OrdinalIgnoreCase))return;
            if(disk is null)
            {
                try{disk=Read();}
                catch(Exception e)when(e is IOException or ArgumentException or InvalidOperationException or InvalidDataException or UnauthorizedAccessException or OverflowException)
                {End(false,e.Message);return;}
                log($"HOLY_FARM052_COLD_DISK field={Key} wheat={disk} expected={expected} writes=False");
                if(disk!=expected){End(false,"disk wheat differs from checked pre-save native output");return;}
            }
            if(w.SystemOf<PopulationSystem>()?.Data is not {} p||
               p.Sites.Where(s=>s.InstanceId==Town).Take(2).ToArray() is not [{ } town]||
               town.Record.Id!=TownRecord||p.FactionId(p.FactionOfSite(town.Index))!=Faction||
               town.Buildings.Where(x=>(x.Key==Key||x.RuntimeKey==Key)&&x.BuildingId==WheatFarm&&
                   x.OwnerFactionId==Faction&&!x.Destroyed&&!x.LevelDestroyed&&x.Zone.ToString()==Zone)
                   .Take(2).ToArray() is not [{ } field]||
               w.ActiveZones?.Contains(field.Zone)!=true||w.LoadedZones?.Contains(field.Zone)!=true||
               w.Machines.All.Where(m=>m.Site=="townwork:"+Key&&m.Data.Id==WheatFarm)
                   .Take(2).ToArray() is not [{Farm:{},Output:{} output}]||output.Recipe.Item!=Wheat)
            {
                if(w.Tick>=deadline)End(false,"exact active loaded authored town, field or native machine missing");
                return;
            }
            // First exact live frame: later autonomous harvest is not evidence that saved output restored.
            End(output.Count==expected,output.Count==expected?"exact disk and first live wheat agree":"first exact live wheat differs; no hydration or retry",output.Count);
        }
        int Read()
        {
            var native=SaveGame.Load(slot);
            if(native.Zones.Values.Where(z=>z.Coordinate.ToString()==Zone).Take(2).ToArray() is not [{ } z]||
               z.BuildingList?.Instances.Where(i=>i.Id is Key or Bare).Take(2).ToArray() is not [{ } instance]||
               instance.Target!=WheatFarm||
               instance.Position.X!=-36326.484f||instance.Position.Z!=-29869.574f)
                throw new InvalidDataException("exact native archive field link, record or placement absent/ambiguous");
            var ids=instance.States.ToHashSet(StringComparer.Ordinal);
            if(ids.Count!=instance.States.Count)throw new InvalidDataException("duplicate native field state links");
            var states=z.File.Records.Where(x=>ids.Contains(x.StringId)&&
                x.RecordType==FcsRecordType.InventoryState).Take(2).ToArray();
            if(states is not [{ } inv])throw new InvalidDataException("exact linked field InventoryState absent/ambiguous");
            var items=SaveInventory.Read(z.File,inv).Where(x=>x.Section=="out").Take(513).ToArray();
            if(items.Length>512||items.Any(x=>x.BaseId!=Wheat||x.Quantity<=0))
                throw new InvalidDataException("unexpected/non-positive output entries in exact native inventory");
            return items.Sum(x=>x.Quantity);
        }
    }
}
