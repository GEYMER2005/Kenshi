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

// Opt-in restore of existing plain-item NPC expansion depots. Never a source of new deliveries.
internal sealed record DepotScope(string SaveFolder,string Site,string BuildingRecord,string FactionRecord,int TownSite,string Item,bool AllowEmpty=false,string[]? AdditionalItems=null)
{
    internal IEnumerable<string> DeclaredItems() => new[]{Item}.Concat(AdditionalItems ?? []);
    internal bool Accepts(string item) => item==Item || (AdditionalItems?.Contains(item,StringComparer.Ordinal) ?? false);
    static bool ExactId(string id) => !string.IsNullOrWhiteSpace(id) && id.Length<=160 && id.Trim()==id && !id.Any(char.IsControl);

    internal static DepotScope[] ReadConfigs(string folder)
    {
        string single=Path.Combine(folder,"native-depot-load.json");
        string plural=Path.Combine(folder,"native-depot-loads.json");
        bool one=File.Exists(single),many=File.Exists(plural);
        if(!one&&!many)return [];
        if(one&&many)throw new InvalidDataException("Choose the single or the plural depot configuration, not both.");
        string file=one?single:plural;
        if(new FileInfo(file).Length>(one?4096:32768))throw new InvalidDataException("Depot scope file too large.");
        var opts=new JsonSerializerOptions{RespectRequiredConstructorParameters=true,UnmappedMemberHandling=System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow};
        string json=File.ReadAllText(file);
        DepotScope?[]? configs=one?new DepotScope?[]{JsonSerializer.Deserialize<DepotScope>(json,opts)}:JsonSerializer.Deserialize<DepotScope[]>(json,opts);
        if(configs is null || (one && configs.Length!=1) || (many && configs.Length is <2 or >16))
            throw new InvalidDataException("Expected 2 to 16 explicitly scoped depots in the plural file.");
        var keys=new Dictionary<string,HashSet<string>>(OperatingSystem.IsWindows()?StringComparer.OrdinalIgnoreCase:StringComparer.Ordinal);
        var verified=new List<DepotScope>(configs.Length);
        foreach(var d in configs)
        {
            if(d is null || string.IsNullOrWhiteSpace(d.SaveFolder) || d.SaveFolder.Trim()!=d.SaveFolder ||
               NativeShopScope.Normalize(d.SaveFolder) is not {} p ||
               new[]{d.Site,d.BuildingRecord,d.FactionRecord}.Any(x=>!ExactId(x)) ||
               d.AdditionalItems is {Length:0 or >3} || d.DeclaredItems().Any(x=>!ExactId(x)) ||
               d.DeclaredItems().Distinct(StringComparer.Ordinal).Count()!=d.DeclaredItems().Count() || d.TownSite<0)
                throw new InvalidDataException("Expected an absolute depot save and its exact IDs.");
            if(!keys.TryGetValue(p,out var sites))keys.Add(p,sites=new(StringComparer.Ordinal));
            if(!sites.Add(d.Site))throw new InvalidDataException("A physical depot can only appear once per exact save.");
            verified.Add(d with{SaveFolder=p});
        }
        return verified.ToArray();
    }

    internal static void TryRegister(ModContext c)
    {
        try
        {
            var configs=ReadConfigs(c.Folder);
            if(configs.Length==0)return;
            var reader=typeof(MachineSave).GetMethod("ReadInventory",BindingFlags.Static|BindingFlags.NonPublic,null,
                [typeof(SaveGame),typeof(BuildSite),typeof(Machine),typeof(ItemFactory)],null);
            var stage=typeof(MachineSave).GetMethod("PutItems",BindingFlags.Static|BindingFlags.NonPublic,null,
                [typeof(Machine),typeof(System.Collections.Generic.List<SaveItem>),typeof(ItemFactory),typeof(bool)],null);
            if(reader?.ReturnType!=typeof(void) || stage?.ReturnType!=typeof(void))throw new NotSupportedException("Native depot loader signature differs.");
            bool many=configs.Length>1;
            var ordered=configs.OrderBy(d=>d.SaveFolder,StringComparer.Ordinal).ThenBy(d=>d.Site,StringComparer.Ordinal).ToArray();
            for(int i=0;i<ordered.Length;i++)
            {
                var choice=ordered[i];
                c.AddSystem(many?$"native-depot-load-{i+1}":"native-depot-load",
                    _=>new DepotRestore(choice,reader,stage,c.Log,many),SystemAnchor.End);
            }
            if(many)c.Log($"DEPOT_LOAD registered {ordered.Length} separate exact depot scopes.");
        }
        catch(Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException or JsonException or ArgumentException or NotSupportedException)
        {c.LogError("DEPOT_LOAD disabled: "+e.Message);}
    }
}

internal sealed class DepotRestore(DepotScope scope,MethodInfo reader,MethodInfo stage,Action<string> log,bool waitForActive=false) : ITickSystem,IWorldReady
{
    bool handled;
    DepotSaveStamp? launched;

    bool MatchesWorld(World w) => w.Settings.Server is null && w.Players.Seats.Count==1 &&
       string.Equals(NativeShopScope.Normalize(w.Start.SaveFolder),scope.SaveFolder,
                OperatingSystem.IsWindows()?StringComparison.OrdinalIgnoreCase:StringComparison.Ordinal);

    public void Ready(World w,bool fromSave)
    {
        if(w.Settings.Server is not null ||
           !string.Equals(NativeShopScope.Normalize(w.Start.SaveFolder),scope.SaveFolder,
            OperatingSystem.IsWindows()?StringComparison.OrdinalIgnoreCase:StringComparison.Ordinal))return;
        if(fromSave && DepotSaveStamp.Read(scope.SaveFolder) is {} stamp)launched=stamp;
    }

    bool SameGeneration() => launched is {} stamp && DepotSaveStamp.Read(scope.SaveFolder)==stamp;
    static bool Matches(Inventory grid,IReadOnlyDictionary<string,long> expected)
    {
        if(grid.Items.Any(x=>x.Quantity<=0 || x.Contents is not null || !expected.ContainsKey(x.Record)))return false;
        var actual=grid.Items.GroupBy(x=>x.Record,StringComparer.Ordinal)
            .ToDictionary(g=>g.Key,g=>g.Sum(x=>(long)x.Quantity),StringComparer.Ordinal);
        return actual.Count==expected.Count && expected.All(x=>actual.TryGetValue(x.Key,out var count)&&count==x.Value);
    }
    static void Check(bool ok,string reason){if(!ok)throw new InvalidDataException(reason);}
    public void SlowWorld(World w)
    {
        if(handled || w.Tick<1)return;
        if(!MatchesWorld(w))
        { handled=true;log("DEPOT_LOAD skipped: save or solo scope mismatch.");return; }
        if(w.SystemOf<ProductionSystem>() is not {} prod || w.SystemOf<PopulationSystem>() is not {} pop)return;
        var exactSite=w.Buildings.Find(scope.Site);
        // For plural scopes, a distant or unmaterialized site is still unknown, not invalid/empty.
        if(waitForActive && (exactSite is null || w.ActiveZones?.Contains(exactSite.Zone)!=true ||
                             w.LoadedZones?.Contains(exactSite.Zone)!=true))return;
        handled=true;
        try
        {
            int owner=pop.Data.FactionIndex(scope.FactionRecord);
            var s=exactSite;
            Check(owner>=0 && owner!=w.Player.Faction && s is {Complete:true,TownBuilt:true} &&
                s.Owner==owner && s.TownSiteIndex==scope.TownSite && s.Record==scope.BuildingRecord,
                "depot or owner does not match");
            Check(SameGeneration(),"save slot changed since load; no serialized stock applied");
            var save=SaveGame.Load(scope.SaveFolder);
            Check(SameGeneration(),"save slot changed during read; no serialized stock applied");
            Check(save.Zones.TryGetValue(s!.Zone,out var zone),"zone not saved");
            var instance=zone!.BuildingList?.Instances.Where(x=>x.Id==s.Id && x.Target==s.Record).Take(2).ToArray();
            Check(instance is [{ }],"exact building instance not found");
            var refs=instance![0].States.ToHashSet(StringComparer.Ordinal);
            var states=zone.File.Records.Where(x=>refs.Contains(x.StringId)).ToArray();
            Check(states.Count(x=>x.RecordType==FcsRecordType.GamestateBuilding &&
                 x.Strings.GetValueOrDefault("owner faction ID")==scope.FactionRecord)==1,"saved owner does not match");
            var inventories=states.Where(x=>x.RecordType==FcsRecordType.InventoryState).Take(2).ToArray();
            if(inventories.Length==0 && scope.AllowEmpty)
            {
                // A missing saved inventory is not evidence that an old stock balance was zero.
                // Opt-in only: materialize the existing verified depot and retain its live empty grid.
                var empty=prod.Ensure(w,s);
                Check(empty?.Storage is {Items.Count:0} && empty.Data.IsStorage && !empty.Data.IsProducer &&
                      scope.DeclaredItems().All(id=>pop.Data.Db.Find(id)?.Type==FcsRecordType.Item && empty.Data.Accepts(id,FcsRecordType.Item)),"opted-in empty depot could not be verified");
                log($"DEPOT_LOAD left native empty grid unchanged site={s.Id}; no saved items applied");
                return;
            }
            Check(inventories.Length==1,"saved inventory missing or ambiguous");
            var items=SaveInventory.Read(zone.File,inventories[0]);
            Check(items.Count>0 && items.All(x=>scope.Accepts(x.BaseId) && x.Quantity>0 && x.Section=="backpack_content") &&
                  scope.DeclaredItems().All(id=>pop.Data.Db.Find(id)?.Type==FcsRecordType.Item),"unsupported or unscoped persisted cargo");
            var target=prod.Ensure(w,s);
            Check(target?.Storage is {Items.Count:0} && target.Data.IsStorage && !target.Data.IsProducer &&
                  scope.DeclaredItems().All(id=>target.Data.Accepts(id,FcsRecordType.Item)),"depot grid not pristine or item not accepted");
            var live=target!.Storage!;
            var expected=items.GroupBy(x=>x.BaseId,StringComparer.Ordinal).ToDictionary(g=>g.Key,g=>g.Sum(x=>(long)x.Quantity),StringComparer.Ordinal);
            var dry=new Machine{Site=target.Site,Data=target.Data,Position=target.Position,Storage=live.Copy()};
            stage.Invoke(null,[dry,items,prod.Items,false]);
            Check(Matches(dry.Storage!,expected),"saved stock would not fit intact");
            try
            {
                Check(SameGeneration(),"save slot changed before native apply; no serialized stock applied");
                reader.Invoke(null,[save,s,target,prod.Items]);
                Check(Matches(live,expected),"native restore differed from dry run");
            }
            catch
            {
                // Pristine grid confirmed above; unexpected partial application cannot become delivered stock.
                live.Items.Clear();
                throw;
            }
            w.Machines.Touch();
            log($"DEPOT_LOAD repaired exact saved stock site={s.Id} units={expected.Values.Sum()} sku={expected.Count}");
        }
        catch(Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or InvalidDataException or TargetInvocationException or InvalidOperationException)
        {log("DEPOT_LOAD quarantined: "+e.GetBaseException().Message);}
    }
}







