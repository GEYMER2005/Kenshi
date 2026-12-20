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
    internal enum WorkLane { NotApplicable, Unattended, Operate, Farm, Craft, FuelSupply, Research, Unknown }
    internal sealed record Input(string Item,double Rate,string NativeUnit,int? NativeSlot=null,int? Capacity=null);
    internal sealed record Recipe(string Site,string NativeRecipe,string Kind,string? Output,
        IReadOnlyList<Input> Inputs,float? NativeHours,int MaxOperators,bool Unattended,bool Valid,string Status,string? Functionality,int NativeSkill,float NativeWorkRate,WorkLane Lane,float NativePowerOutput,int? OutputCapacity);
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
        bool Resolved(string id)=>!string.IsNullOrEmpty(id)&&db.Records.ContainsKey(id)&&data.Items.Info(id) is not null;
        bool Rates(IEnumerable<Input> ins)=>ins.All(x=>Resolved(x.Item)&&double.IsFinite(x.Rate)&&x.Rate>=0);
        foreach(var entry in db.Records.Values.Where(r=>r.Type==FcsRecordType.Building).OrderBy(r=>r.StringId,StringComparer.Ordinal))
        {
            string site=entry.StringId; records++;
            if(construction.Data(site) is {} build)
            {
                var ingredients=build.Materials.Select(x=>new Input(x.Item,x.Required,"per-site")).ToArray();
                var known=Rates(ingredients);
                buildings.Add(new(site,ingredients,known,known?"discovered":"invalid or unresolved construction material"));
            }
            if(production.Data(site) is not {} machine)continue;
            var inputs=machine.Inputs.Select((x,slot)=>new Input(x.Item,x.Rate,"per-native-output-progress",slot,x.Capacity)).ToArray();
            WorkLane lane=machine.IsStorage?WorkLane.NotApplicable:machine.Craft is not null?WorkLane.Craft:
                machine.Farm is not null?WorkLane.Farm:machine.IsFuelGenerator?WorkLane.FuelSupply:
                machine.IsResearch?WorkLane.Research:machine.IsProducer?(machine.Unattended?WorkLane.Unattended:WorkLane.Operate):WorkLane.Unknown;
            var physicalRefs=entry.GetReferences("functionality").ToArray();
            var function=machine.Functionality is {} key?db.Find(key):null;
            bool rawValid=physicalRefs.Length<=1&&(physicalRefs.Length==0||function is not null)&&
                (function is null||function.GetReferences("consumes").All(x=>Resolved(x.TargetStringId))&&
                 function.GetReferences("produces").Take(2).Count()<=1&&
                 function.GetReferences("produces").All(x=>Resolved(x.TargetStringId)));
            bool rateValid=float.IsFinite(machine.Rate)&&machine.Rate>=0&&machine.MaxOperators>=0&&float.IsFinite(machine.PowerOutput)&&
                inputs.All(x=>x.Capacity is >=0)&&(machine.Output?.Capacity is null or >0);
            if(machine.Craft is {} craft)
            {
                foreach(var option in craft.Options.GroupBy(x=>x.Key,StringComparer.Ordinal))
                {
                    if(option.Count()!=1)
                    {recipes.Add(new(site,option.Key,"craft",null,[],null,machine.MaxOperators,machine.Unattended,false,"ambiguous native option",machine.Functionality,machine.Stat,machine.Rate,lane,machine.PowerOutput,machine.Output?.Capacity));continue;}
                    var selected=option.Single();
                    var resolved=craft.Recipe(db,constants,selected,machine.Inputs);
                    var consumed=resolved.Inputs.Select(x=>new Input(x.Item,x.PerItem,"per-item")).ToArray();
                    float hours=(float)resolved.Hours;
                    var valid=rawValid&&rateValid&&Resolved(selected.Item)&&Rates(consumed)&&float.IsFinite(hours)&&hours>0;
                    recipes.Add(new(site,option.Key,"craft",selected.Item,consumed,hours,machine.MaxOperators,machine.Unattended,valid,
                        valid?"discovered":"invalid or unresolved native craft definition",machine.Functionality,machine.Stat,machine.Rate,lane,machine.PowerOutput,machine.Output?.Capacity));
                }
            }
            else
            {
                var kind=machine.Farm is not null?"farm":machine.IsFuelGenerator?"fuel":machine.IsProducer?"producer":machine.IsStorage?"storage":machine.IsConsumer?"consumer":"other";
                string? output=machine.Output is {} o?o.Item:null;
                bool paths=Rates(inputs)&&(output is null||Resolved(output));
                // Items produced by a recipe are not proof that the live machine is stocked,
                // started, powered, staffed, or able to emit. Farms and fuel retain their own rules.
                var valid=rawValid&&rateValid&&paths&&(!machine.IsProducer||output is not null)&&kind!="other";
                recipes.Add(new(site,site,kind,output,inputs,null,machine.MaxOperators,machine.Unattended,valid,
                    valid?"discovered":"inspect raw links, rates or unsupported runtime mode",machine.Functionality,machine.Stat,machine.Rate,lane,machine.PowerOutput,machine.Output?.Capacity));
            }
        }
        return new(recipes.AsReadOnly(),buildings.AsReadOnly(),records);
    }
}
