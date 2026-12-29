using System;
using System.Linq;
using Meitou.Content;
using Meitou.Data;
using Meitou.Data.Fcs;
using Meitou.Data.Gameplay;
using Meitou.Data.Gameplay.Construction;
using Meitou.Data.World;

internal static class DryFixtureAudit
{
    internal static void Check(GameInstall install,LoadOrder order,GameDatabase db)
    {
        const string stone="1515-gamedata.base", result="580-gamedata.base";
        var world=WorldLevelData.Load(install,order,true);
        var quarry=world.Buildings().Single(b=>b.Key=="42.13:366-Newwworld-INGAME");
        var processor=world.Buildings().Single(b=>b.Key=="42.13:370-Newwworld-INGAME");
        var donor=MachineData.From(db,db.Find(quarry.BuildingId)!);
        var target=MachineData.From(db,db.Find(processor.BuildingId)!);
        if(donor is not {Function:MachineData.MineFunction, Farm:null, Output:{Item:stone,Capacity:>0}}||
           donor.Inputs.Count!=0||target is not {Function:MachineData.RefineryFunction, Farm:null, Output:{Item:result,Capacity:>0}}||
           target.Inputs is not [{Item:stone,Rate:>0,Capacity:>0}])
            throw new InvalidOperationException("Native dry pair changed.");
        var manual=db.Records.Values.Where(r=>r.Type==FcsRecordType.Building&&r.FirstTarget("functionality")==target.Functionality)
            .Select(r=>MachineData.From(db,r)).Where(m=>m is { PowerOutput:0, Farm:null }&&m.Inputs is [{Item:stone,Rate:>0,Capacity:>0}])
            .ToArray();
        if(manual.Length==0)throw new InvalidOperationException("No authored unpowered recipe alternative.");
        var nativeFarmer=db.Find("43929-rebirth.mod");
        var role=SquadTemplate.From(db.Find("43928-rebirth.mod")!);
        if(nativeFarmer?.GetInt("NPC class",-1)!=4||role.Slaves.Count!=0||role.Prisoners.Count!=0||role.RoamingMilitary||
           !role.Squad.Any(x=>x.Id==nativeFarmer.StringId)&&role.Leader?.Id!=nativeFarmer.StringId||
           role.AiPackages.Count==0)
            throw new InvalidOperationException("Native civilian production template not attested.");
        Console.WriteLine($"FCS pair: {donor.Id}/{donor.Functionality} -> {target.Id}/{target.Functionality}; {stone} -> {result}; target power={target.PowerOutput}");
        Console.WriteLine($"FCS unpowered target alternatives: {string.Join(", ",manual.Select(m=>m!.Id))}");
        Console.WriteLine($"FCS civilian {nativeFarmer.StringId} template={role.Id} packages={string.Join(",",role.AiPackages.Select(p=>p.Id))}; no captive links");
        Console.WriteLine("QA-only feasibility; no fixture mounted, stock created, endpoint assigned, or engine/runtime started.");
    }
}
