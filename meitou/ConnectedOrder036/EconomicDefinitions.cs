using System;
using System.Collections.Generic;
using System.Linq;
using Meitou.Data.Fcs;
using Meitou.Data.Gameplay;
using Meitou.Simulation;
using Meitou.Simulation.Construction;
using Meitou.Simulation.Population;
using Meitou.Simulation.Production;

namespace LivingEconomyBridge.ConnectedOrder;

/// Read-only index of the merged live game's definitions. This is not a stock ledger,
/// a worker assignment, or permission to create inventories, orders or output.
internal static class EconomicDefinitions
{
    internal sealed record Input(string Item,float Rate, string NativeUnit);
    internal sealed record Recipe(string Site,string NativeRecipe,string Kind,string? Output,
        IReadOnlyList<Input> Inputs,float? NativeHours,int MaxOperators,bool Unattended,bool Valid,string Status);
    internal sealed record BuildingNeed(string Site,IReadOnlyList<Input> Inputs,bool Valid,string Status);
    internal sealed record Snapshot(IReadOnlyList<Recipe> Recipes,IReadOnlyList<BuildingNeed> Construction,int BuildingRecords);

    internal static Snapshot? Scan(World world)
    {
        if(world.SystemOf<PopulationSystem>()?.Data is not {} data ||
           world.SystemOf<ProductionSystem>() is not {} production ||
           world.SystemOf<ConstructionSystem>() is not {} construction)return null;
        var db=data.Db;
        var constants=GameConstants.FromDatabase(db);
        var recipes=new List<Recipe>(); var buildings=new List<BuildingNeed>(); int records=0;
        bool Resolved(string id)=>!string.IsNullOrEmpty(id)&&db.Records.ContainsKey(id);
        bool Rates(IEnumerable<Input> ins)=>ins.All(x=>Resolved(x.Item)&&float.IsFinite(x.Rate)&&x.Rate>=0);
        foreach(var entry in db.Records.Values.Where(r=>r.Type==FcsRecordType.Building).OrderBy(r=>r.StringId,StringComparer.Ordinal))
        {
            string site=entry.StringId; records++;
            if(construction.Data(site) is {} build)
            {
                var ingredients=build.Materials.Select(x=>new Input(x.Item,(float)x.Required,"per-site")).ToArray();
                var known=Rates(ingredients);
                buildings.Add(new(site,ingredients,known,known?"discovered":"invalid or unresolved construction material"));
            }
            if(production.Data(site) is not {} machine)continue;
            var inputs=machine.Inputs.Select(x=>new Input(x.Item,(float)x.Rate,"per-native-operation")).ToArray();
            if(machine.Craft is {} craft)
            {
                foreach(var option in craft.Options.GroupBy(x=>x.Key,StringComparer.Ordinal))
                {
                    if(option.Count()!=1)
                    {recipes.Add(new(site,option.Key,"craft",null,[],null,machine.MaxOperators,machine.Unattended,false,"ambiguous native option"));continue;}
                    var selected=option.Single();
                    var resolved=craft.Recipe(db,constants,selected,machine.Inputs);
                    var consumed=resolved.Inputs.Select(x=>new Input(x.Item,(float)x.PerItem,"per-item")).ToArray();
                    float hours=(float)resolved.Hours;
                    var valid=Resolved(selected.Item)&&Rates(consumed)&&float.IsFinite(hours)&&hours>0;
                    recipes.Add(new(site,option.Key,"craft",selected.Item,consumed,hours,machine.MaxOperators,machine.Unattended,valid,
                        valid?"discovered":"invalid native craft definition"));
                }
            }
            else
            {
                var kind=machine.Farm is not null?"farm":machine.IsFuelGenerator?"fuel":machine.IsProducer?"producer":machine.IsStorage?"storage":machine.IsConsumer?"consumer":"other";
                string? output=machine.Output is {} o?o.Item:null;
                bool paths=Rates(inputs)&&(output is null||Resolved(output));
                // Items produced by a recipe are not proof that the live machine is stocked,
                // started, powered, staffed, or able to emit. Farms and fuel retain their own rules.
                var valid=paths&&(!machine.IsProducer||output is not null)&&kind!="other";
                recipes.Add(new(site,site,kind,output,inputs,null,machine.MaxOperators,machine.Unattended,valid,
                    valid?"discovered":"inspect native definition or runtime mode"));
            }
        }
        return new(recipes.AsReadOnly(),buildings.AsReadOnly(),records);
    }
}
