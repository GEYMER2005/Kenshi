from pathlib import Path
import sys
src,dst=map(Path,sys.argv[1:]);dst.mkdir(exist_ok=True)
def patch(path, changes):
    s=(src/path).read_text()
    for old,new in changes:
        assert s.count(old)==1,(path,old,s.count(old))
        s=s.replace(old,new)
    (dst/(Path(path).name)).write_text(s)
patch('Ai/TownPlaceIndex.cs',[
('''        foreach (string gone in _standIns.Keys.Where(id => !seen.Contains(id)).ToList())''','''#if LEB_RUNTIME_WORKPLACE_QA
        if (RuntimeWorkplace.KeepStandIn(world,data) is {} key) seen.Add(key);
#endif
        foreach (string gone in _standIns.Keys.Where(id => !seen.Contains(id)).ToList())'''),
('''            index._places[site] = layout with { Stock = stock,''','''#if LEB_RUNTIME_WORKPLACE_QA
            if (layout.Workplaces.Any(b=>b.RuntimeKey!=null))
            {
                layout=layout with { Workplaces=[..layout.Workplaces.Where(b=>b.RuntimeKey==null)] };
                index._workplacesChanged=true;
            }
            if (RuntimeWorkplace.OfTown(world,data,site) is {} admitted)
            {
                int fn=ai.FunctionOf(admitted.Record);
                if (fn>=0 && (WorkFunctions >> fn & 1)!=0 && NeedsWork(world,admitted,fn))
                {
                    layout=layout with { Workplaces=[..layout.Workplaces,index.StandIn(admitted,fn)] };
                    index._workplacesChanged=true;
                }
            }
#endif
            index._places[site] = layout with { Stock = stock,''')])
patch('Ai/AiSystem.cs',[
('''        mind.WorkRange = aimed is null ? WorkReach : WorkRangeOf(aimed);''','''#if LEB_RUNTIME_WORKPLACE_QA
        if(aimed is {} candidate && table.Cold(slot) is {} actual &&
            (!RuntimeWorkplace.Allowed(world,candidate,actual.Faction,town.Site)
             || !RuntimeWorkplace.Allowed(world,candidate,actual.Faction,mind.Squad.Town)))
        {
            AbandonWork(actual,mind);
            Become(world,slot,CharacterTask.Idle);
            return;
        }
#endif
        mind.WorkRange = aimed is null ? WorkReach : WorkRangeOf(aimed);'''),
('''    public bool HoldWorkSlot(World world, string building, CharacterId worker) => ModWork.Hold(world, building, worker);''','''    public bool HoldWorkSlot(World world, string building, CharacterId worker) =>
#if LEB_RUNTIME_WORKPLACE_QA
        RuntimeWorkplace.MayHold(world,building,worker) &&
#endif
        ModWork.Hold(world, building, worker);'''),
('''            return HasFreeSlot(assigned, held) && WorksAt(world, assigned, type) ? assigned : null;''','''            return HasFreeSlot(assigned, held) && WorksAt(world, assigned, type)
#if LEB_RUNTIME_WORKPLACE_QA
                && RuntimeWorkplace.Allowed(world,assigned,world.Characters.Cold(self.Slot)?.Faction??-1,town.Site)
                && RuntimeWorkplace.Allowed(world,assigned,world.Characters.Cold(self.Slot)?.Faction??-1,world.Squads.Find(world.Characters.Cold(self.Slot)?.SquadId??-1)?.Town??-1)
#endif
                ? assigned : null;'''),
('''        if (world.JobScoreFilters.Active) return ScoredWork.Pick(this, world, self, list, epoch, type, held);''','''#if LEB_RUNTIME_WORKPLACE_QA
        if (RuntimeWorkplace.HasAdmission(world))
            list = [..list.Where(b=>RuntimeWorkplace.Allowed(world,b,world.Characters.Cold(self.Slot)?.Faction??-1,town.Site)
                && RuntimeWorkplace.Allowed(world,b,world.Characters.Cold(self.Slot)?.Faction??-1,world.Squads.Find(world.Characters.Cold(self.Slot)?.SquadId??-1)?.Town??-1))];
#endif
        if (world.JobScoreFilters.Active) return ScoredWork.Pick(this, world, self, list, epoch, type, held);'''),
('''        HasFreeSlot(building, mind.WorkPost)
        && FarmNeedsWork(world, building)''','''        HasFreeSlot(building, mind.WorkPost)
#if LEB_RUNTIME_WORKPLACE_QA
        && RuntimeWorkplace.Allowed(world,building,mind.Squad.Faction,town.Site)
        && RuntimeWorkplace.Allowed(world,building,mind.Squad.Faction,mind.Squad.Town)
#endif
        && FarmNeedsWork(world, building)''')])
patch('Production/ProductionSystem.TownWork.cs',[
('''    public Crime.StealSource? TownGoods(string site)''','''    public Crime.StealSource? TownGoods(World world,string site)
    {
#if LEB_RUNTIME_WORKPLACE_QA
        if (Ai.RuntimeWorkplace.Goods(world,site) is {} runtime)
            return new(site,runtime.Owner,runtime.Id,runtime.Position,runtime.Record,runtime.Parent);
#endif
        return TownGoods(site);
    }
    public Crime.StealSource? TownGoods(string site)'''),
('''            if (MachineFor(world, building, mind.WorkOwner)''','''#if LEB_RUNTIME_WORKPLACE_QA
            if (!Ai.RuntimeWorkplace.Allowed(world,building,cold.Faction,mind.Squad.Town)
                || !Ai.RuntimeWorkplace.Allowed(world,building,mind.WorkOwner,mind.WorkTown.Site))
            {
                Ai.AiSystem.AbandonWork(cold,mind);
                continue;
            }
#endif
            if (MachineFor(world, building, mind.WorkOwner)''')])
patch('Production/ProductionSystem.cs',[('var goods = TownGoods(take.Site);','var goods = TownGoods(world,take.Site);')])
patch('Production/ProductionSystem.Jobs.cs',[('TownGoods(m.Site)','TownGoods(world,m.Site)')])
patch('Player/HeldItemTheft.cs',[('TownGoods(site)','TownGoods(world,site)')])
patch('Trading/BlueprintReading.cs',[('production.TownGoods(site)','production.TownGoods(world,site)')])
