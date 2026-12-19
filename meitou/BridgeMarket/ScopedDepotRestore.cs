using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using Meitou.Data.Fcs;
using Meitou.Data.Save;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Construction;
using Meitou.Simulation.Items;
using Meitou.Simulation.Population;
using Meitou.Simulation.Production;
using Meitou.Simulation.Saving;

namespace LivingEconomyBridge.Market;

// Opt-in restore of one existing plain-item NPC expansion depot. Never a source of new deliveries.
internal sealed record DepotScope(string SaveFolder,string Site,string BuildingRecord,string FactionRecord,int TownSite,string Item)
{
    internal static void TryRegister(ModContext c)
    {
        string file=Path.Combine(c.Folder,"native-depot-load.json");
        if(!File.Exists(file))return;
        try
        {
            if(new FileInfo(file).Length>4096)throw new InvalidDataException("Depot scope file too large.");
            var d=JsonSerializer.Deserialize<DepotScope>(File.ReadAllText(file),
                new JsonSerializerOptions{RespectRequiredConstructorParameters=true,UnmappedMemberHandling=System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow});
            if(d is null || NativeShopScope.Normalize(d.SaveFolder) is not {} p ||
                new[]{d.Site,d.BuildingRecord,d.FactionRecord,d.Item}.Any(x=>string.IsNullOrWhiteSpace(x) || x.Trim()!=x || x.Any(char.IsControl)) || d.TownSite<0)
                throw new InvalidDataException("Expected one absolute depot save and its exact IDs.");
            var reader=typeof(MachineSave).GetMethod("ReadInventory",BindingFlags.Static|BindingFlags.NonPublic,null,
                [typeof(SaveGame),typeof(BuildSite),typeof(Machine),typeof(ItemFactory)],null);
            var stage=typeof(MachineSave).GetMethod("PutItems",BindingFlags.Static|BindingFlags.NonPublic,null,
                [typeof(Machine),typeof(System.Collections.Generic.List<SaveItem>),typeof(ItemFactory),typeof(bool)],null);
            if(reader?.ReturnType!=typeof(void) || stage?.ReturnType!=typeof(void))throw new NotSupportedException("Native depot loader signature differs.");
            c.AddSystem("native-depot-load",_=>new DepotRestore(d with{SaveFolder=p},reader,stage,c.Log),SystemAnchor.End);
        }
        catch(Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException or JsonException or ArgumentException or NotSupportedException)
        {c.LogError("DEPOT_LOAD disabled: "+e.Message);}
    }
}

internal sealed class DepotRestore(DepotScope scope,MethodInfo reader,MethodInfo stage,Action<string> log) : ITickSystem
{
    bool handled;
    static long Count(Inventory grid)=>grid.Items.Sum(x=>(long)x.Quantity);
    static void Check(bool ok,string reason){if(!ok)throw new InvalidDataException(reason);}
    public void SlowWorld(World w)
    {
        if(handled || w.Tick<1)return;
        if(w.Settings.Server is not null || w.Players.Seats.Count!=1 ||
            !string.Equals(NativeShopScope.Normalize(w.Start.SaveFolder),scope.SaveFolder,
                OperatingSystem.IsWindows()?StringComparison.OrdinalIgnoreCase:StringComparison.Ordinal))
        { handled=true;log("DEPOT_LOAD skipped: save or solo scope mismatch.");return; }
        if(w.SystemOf<ProductionSystem>() is not {} prod || w.SystemOf<PopulationSystem>() is not {} pop)return;
        handled=true;
        try
        {
            int owner=pop.Data.FactionIndex(scope.FactionRecord);
            var s=w.Buildings.Find(scope.Site);
            Check(owner>=0 && owner!=w.Player.Faction && s is {Complete:true,TownBuilt:true} &&
                s.Owner==owner && s.TownSiteIndex==scope.TownSite && s.Record==scope.BuildingRecord,
                "depot or owner does not match");
            var save=SaveGame.Load(scope.SaveFolder);
            Check(save.Zones.TryGetValue(s!.Zone,out var zone),"zone not saved");
            var instance=zone!.BuildingList?.Instances.Where(x=>x.Id==s.Id && x.Target==s.Record).Take(2).ToArray();
            Check(instance is [{ }],"exact building instance not found");
            var refs=instance![0].States.ToHashSet(StringComparer.Ordinal);
            var states=zone.File.Records.Where(x=>refs.Contains(x.StringId)).ToArray();
            Check(states.Count(x=>x.RecordType==FcsRecordType.GamestateBuilding &&
                 x.Strings.GetValueOrDefault("owner faction ID")==scope.FactionRecord)==1,"saved owner does not match");
            var inventories=states.Where(x=>x.RecordType==FcsRecordType.InventoryState).Take(2).ToArray();
            Check(inventories.Length==1,"saved inventory missing or ambiguous");
            var items=SaveInventory.Read(zone.File,inventories[0]);
            Check(items.Count>0 && items.All(x=>x.BaseId==scope.Item && x.Quantity>0 && x.Section=="backpack_content") &&
                  pop.Data.Db.Find(scope.Item)?.Type==FcsRecordType.Item,"unsupported or mixed persisted cargo");
            var target=prod.Ensure(w,s);
            Check(target?.Storage is {Items.Count:0} && target.Data.IsStorage && !target.Data.IsProducer &&
                  target.Data.Accepts(scope.Item,FcsRecordType.Item),"depot grid not pristine or item not accepted");
            var live=target!.Storage!;
            var expected=items.Sum(x=>(long)x.Quantity);
            var dry=new Machine{Site=target.Site,Data=target.Data,Position=target.Position,Storage=live.Copy()};
            stage.Invoke(null,[dry,items,prod.Items,false]);
            Check(dry.Storage!.Items.All(x=>x.Record==scope.Item && x.Contents is null) &&
                  Count(dry.Storage)==expected,"saved stock would not fit intact");
            try
            {
                reader.Invoke(null,[save,s,target,prod.Items]);
                Check(live.Items.All(x=>x.Record==scope.Item && x.Contents is null) && Count(live)==expected,"native restore differed from dry run");
            }
            catch
            {
                // Pristine grid confirmed above; unexpected partial application cannot become delivered stock.
                live.Items.Clear();
                throw;
            }
            w.Machines.Touch();
            log($"DEPOT_LOAD repaired exact saved stock site={s.Id} units={expected}");
        }
        catch(Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or InvalidDataException or TargetInvocationException or InvalidOperationException)
        {log("DEPOT_LOAD quarantined: "+e.GetBaseException().Message);}
    }
}
