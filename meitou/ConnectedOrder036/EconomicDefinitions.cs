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
    // Capabilities are definition-level eligibility, never a live work order.
    internal enum DefinitionCapability { InspectOnly, ExactConstructionBill, NativeManualProduction, NativeAutomaticProduction, NativeCraftQueue }
    internal enum WorkLane { NotApplicable, Unattended, Operate, Farm, Craft, FuelSupply, Research, Unknown }
    internal sealed record Input(string Item,double Rate,string NativeUnit,int? NativeSlot=null,int? Capacity=null);
    internal sealed record Recipe(string Site,string NativeRecipe,string Kind,string? Output,
        IReadOnlyList<Input> Inputs,float? NativeHours,int MaxOperators,bool Unattended,bool Valid,string Status,string? Functionality,int NativeSkill,float NativeWorkRate,WorkLane Lane,float NativePowerOutput,int? OutputCapacity)
    {
        internal string BuildingRecord=>Site;
        internal DefinitionCapability Capability { get; init; }
        internal bool IsAutomatic { get; init; }
        internal float PowerCapacity { get; init; }
        internal int PowerOperators { get; init; }
        internal int NativeResource { get; init; }
        internal bool HasFarmRules { get; init; }
        internal string? CraftKind { get; init; }
        internal string? CraftModel { get; init; }
        internal int? CraftLevel { get; init; }
        internal int? CraftStore { get; init; }
        internal int? NativeCraftSections { get; init; }
        internal string? CapabilityLimit { get; init; }
    }
    internal sealed record BuildingNeed(string Site,IReadOnlyList<Input> Inputs,bool Valid,string Status)
    {
        internal string BuildingRecord=>Site;
        internal double NativeTarget { get; init; }
        internal double NativeRate { get; init; }
        internal DefinitionCapability Capability { get; init; }
    }
    internal sealed record Snapshot(IReadOnlyList<Recipe> Recipes,IReadOnlyList<BuildingNeed> Construction,int BuildingRecords);

    internal static bool CraftShapeEligible(bool decoded,bool powerDefinition,float rate,int declared,int sections,IReadOnlyList<Input> slots)=>
        decoded&&powerDefinition&&float.IsFinite(rate)&&rate>0&&slots.Count>0&&declared==slots.Count&&
        slots.Count<=sections&&slots.Select(x=>x.NativeSlot).SequenceEqual(Enumerable.Range(0,slots.Count).Select(i=>(int?)i))&&
        slots.All(x=>x.Capacity>0&&double.IsFinite(x.Rate)&&x.Rate>0);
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
        bool Strict(IEnumerable<Input> ins)=>ins.All(x=>Resolved(x.Item)&&double.IsFinite(x.Rate)&&x.Rate>0&&x.NativeSlot is >=0);
        foreach(var entry in db.Records.Values.Where(r=>r.Type==FcsRecordType.Building).OrderBy(r=>r.StringId,StringComparer.Ordinal))
        {
            string site=entry.StringId; records++;
            if(construction.Data(site) is {} build)
            {
                var ingredients=build.Materials.Select((x,slot)=>new Input(x.Item,x.Required,"per-site",slot)).ToArray();
                var known=Rates(ingredients)&&double.IsFinite(build.Target)&&double.IsFinite(build.Rate);
                var capability=known&&ingredients.Length>0&&Strict(ingredients)&&build.Target>0&&build.Rate>0
                    ?DefinitionCapability.ExactConstructionBill:DefinitionCapability.InspectOnly;
                buildings.Add(new(site,ingredients,known,known?"discovered":"invalid or unresolved construction material")
                    {NativeTarget=build.Target,NativeRate=build.Rate,Capability=capability});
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
            Recipe Decorate(Recipe recipe)=>recipe with {IsAutomatic=machine.IsAutomatic, PowerCapacity=machine.PowerCapacity,
                PowerOperators=machine.PowerOperators, NativeResource=machine.Resource,HasFarmRules=machine.Farm is not null};
            bool powerDefinitionValid=float.IsFinite(machine.PowerCapacity)&&machine.PowerCapacity>=0&&machine.PowerOperators>=0;
            if(machine.Craft is {} craft)
            {
                foreach(var option in craft.Options.GroupBy(x=>x.Key,StringComparer.Ordinal))
                {
                    if(option.Count()!=1)
                    {recipes.Add(Decorate(new Recipe(site,option.Key,"craft",null,[],null,machine.MaxOperators,machine.Unattended,false,"ambiguous native option",machine.Functionality,machine.Stat,machine.Rate,lane,machine.PowerOutput,machine.Output?.Capacity)));continue;}
                    var selected=option.Single();
                    var resolved=craft.Recipe(db,constants,selected,machine.Inputs);
                    var consumed=resolved.Inputs.Select((x,i)=>new Input(x.Item,x.PerItem,"per-item",i,i<inputs.Length?inputs[i].Capacity:null)).ToArray();
                    float hours=(float)resolved.Hours;
                    var valid=rawValid&&rateValid&&Resolved(selected.Item)&&Rates(consumed)&&float.IsFinite(hours)&&hours>0;
                    var content=db.Find(selected.Item);
                    var declared=content?.GetReferences("ingredients");
                    int rawRequested=craft.OverridesIngredients||declared is null||declared.Count==0
                        ?inputs.Length:declared.Count;
                    bool exact=CraftShapeEligible(valid,powerDefinitionValid,machine.Rate,rawRequested,craft.Sections,consumed);
                    recipes.Add(Decorate(new Recipe(site,option.Key,"craft",selected.Item,consumed,hours,machine.MaxOperators,machine.Unattended,valid,
                        valid?"discovered":"invalid or unresolved native craft definition",machine.Functionality,machine.Stat,machine.Rate,lane,machine.PowerOutput,machine.Output?.Capacity)
                        {CraftKind=selected.Kind.ToString(),CraftModel=selected.Model,CraftLevel=selected.Level,CraftStore=selected.Store,
                         NativeCraftSections=craft.Sections,
                         Capability=exact?DefinitionCapability.NativeCraftQueue:DefinitionCapability.InspectOnly,
                         CapabilityLimit=exact?"inspect actual queue, runtime slots, readiness and output":"unresolved, truncated or nonpositive ingredient metadata"}));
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
                bool exact=valid&&powerDefinitionValid&&machine.Rate>0&&output is not null&&machine.Output?.Capacity>0&&
                    Strict(inputs)&&inputs.All(x=>x.Capacity>0)&&lane is (WorkLane.Operate or WorkLane.Unattended);
                recipes.Add(Decorate(new Recipe(site,site,kind,output,inputs,null,machine.MaxOperators,machine.Unattended,valid,
                    valid?"discovered":"inspect raw links, rates or unsupported runtime mode",machine.Functionality,machine.Stat,machine.Rate,lane,machine.PowerOutput,machine.Output?.Capacity)
                   {Capability=!exact?DefinitionCapability.InspectOnly:lane==WorkLane.Unattended
                      ?DefinitionCapability.NativeAutomaticProduction:DefinitionCapability.NativeManualProduction,
                    CapabilityLimit=exact?"requires exact live site, slots, owner, resource, power and worker gates":"not a verified producer lane or incomplete metadata"}));
            }
        }
        return new(recipes.AsReadOnly(),buildings.AsReadOnly(),records);
    }
}
