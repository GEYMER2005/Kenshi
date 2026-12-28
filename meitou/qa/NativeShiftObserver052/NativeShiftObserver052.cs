using System;
using System.Globalization;
using System.IO;
using System.Linq;
using Meitou.Data.Gameplay;
using Meitou.Data.Gameplay.Ai;
using Meitou.Data.World;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Carrying;
using Meitou.Simulation.Population;

namespace LivingEconomyBridge.Qa;

/// Isolated observations only. No job assignment, state changes, pickup, or payment.
public sealed class NativeShiftObserver052 : IMod
{
    const string Town="155-rebirth-INGAME", Processor="1863-gamedata.base";
    const string Stone="1515-gamedata.base", Product="580-gamedata.base";
    const string Slot="Bridge-QA-NativeShift052";
    public void Initialize(ModContext ctx)
    {
        if(Environment.GetEnvironmentVariable("LEB052_SHIFT")!="observe"||
           Environment.GetEnvironmentVariable("MEITOU_DATA_DIR") is not {} raw||!Path.IsPathFullyQualified(raw)||
           Environment.GetEnvironmentVariable("LEB052_SHIFT_SITE") is not {Length:>0 and <=180} site||
           !site.All(c=>char.IsAsciiLetterOrDigit(c)||c is '-' or '.' or ':')||
           !ulong.TryParse(Environment.GetEnvironmentVariable("LEB052_SHIFT_WORKER"),NumberStyles.None,CultureInfo.InvariantCulture,out ulong worker)||worker==0)return;
        var profile=Path.TrimEndingDirectorySeparator(Path.GetFullPath(raw));
        var parent=Path.GetDirectoryName(profile);
        string local=Path.TrimEndingDirectorySeparator(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData));
        var saveRoot=Path.Combine(profile,"save");
        var save=Path.Combine(saveRoot,Slot);
        var quick=Path.Combine(save,"quick.save");
        if(parent is null||!string.Equals(Path.GetDirectoryName(parent),local,StringComparison.OrdinalIgnoreCase)||
           !Path.GetFileName(parent).StartsWith("Kenshi-NativeShift052-Run-",StringComparison.Ordinal)||
           Path.GetFileName(profile)!="profile"||!Plain(parent)||!Plain(profile)||!Plain(saveRoot)||!Plain(save)||
           !File.Exists(quick)||(File.GetAttributes(quick)&FileAttributes.ReparsePoint)!=0)return;
        ctx.AddSystem("leb-native-shift-observe",_=>new Probe(ctx.Log,save,site,worker),SystemAnchor.End);
    }

    static bool Plain(string p)=>Directory.Exists(p)&&(File.GetAttributes(p)&FileAttributes.ReparsePoint)==0;

    sealed class Probe(Action<string> log,string save,string site,ulong worker):ITickSystem,IWorldReady
    {
        bool enabled, terminal;
        long deadline,next,sample,asleep,woke,worked;
        int sleepSamples, gaps, best;
        float startedRaw;
        object? machineGeneration;
        static bool Local(World w)=>w.Settings.Server is null&&w.Players.Seats.Count==1;
        public void Ready(World w,bool fromSave)
        {
            enabled=fromSave&&Local(w)&&string.Equals(w.Start.SaveFolder,save,StringComparison.OrdinalIgnoreCase);
            deadline=w.Tick+240000;
            if(enabled)log($"NATIVE_SHIFT052_ARM site={site} worker={worker} readsOnly=True");
        }
        void End(string why,bool output=false)
        {
            terminal=true;
            log($"NATIVE_SHIFT052_END sleepTick={asleep} wakeTick={woke} workTick={worked} furthestStage={best} gaps={gaps} nativeOutput={output} handoff=unobserved wage=not-attempted reason={why}");
        }
        void Gap()
        {
            if(sample!=0)gaps++;
            sample=0;
            sleepSamples=0;
            asleep=woke=worked=0;
            machineGeneration=null;
        }
        public void SlowWorld(World w)
        {
            if(!enabled||terminal||!Local(w)||w.Tick<next||
               !string.Equals(w.Start.SaveFolder,save,StringComparison.OrdinalIgnoreCase))return;
            next=w.Tick+30;
            if(w.Tick>=deadline){End("bounded window ended before full native witness");return;}
            var c=w.Characters;
            var actor=w.LastingIds.Find(new(worker));
            if(w.SystemOf<PopulationSystem>()?.Data is not {} pop||
               pop.Sites.Where(t=>t.InstanceId==Town).Take(2).ToArray() is not [{ } town]||
               w.Buildings.Find(site) is not {TownBuilt:true,Complete:true,Destroyed:false,Stowed:false} build||
               build.Record!=Processor||build.TownSiteIndex!=town.Index||build.Owner!=pop.FactionOfSite(town.Index)||
               build.Owner==w.Player.Faction||w.ActiveZones is not {} zones||!zones.Contains(build.Zone)||
               w.Machines.Find(site) is not {Data:{Unattended:false,IsProducer:true,IsResearch:false,IsFuelGenerator:false},
                    Farm:null,Craft:null,Output:{} product,Inputs.Length:1} machine||
               product.Recipe.Item!=Product||machine.Inputs[0].Rate!=2||!machine.Inputs[0].Takes(Stone)||
               actor.IsNone||!c.IsAlive(actor)||!c.TryResolveNext(actor,out int i)||
               c.Cold(i) is not {IsPlayer:false,Medical:{Dead:false,Incapacitated:false}} npc||
               npc.LastingId.Value!=worker||npc.Faction!=build.Owner||npc.IsImprisoned||
               npc.InCombat||npc.Fleeing||!npc.Carrying.IsNone||!npc.CarriedBy.IsNone||
               !zones.Contains(WorldLayout.ZoneOf(c.Next[i].Position.X,c.Next[i].Position.Z)))
            {Gap();return;}
            int claims=0;
            for(int j=0;j<c.HighWater;j++)
                if(c.Cold(j) is {} live)claims+=live.Jobs.Count(job=>job.Site==site);
            foreach(var group in w.Platoons.All)
                if(group.State.ToString()=="Unloaded"&&group.Stored is {} archived)
                    foreach(var member in archived.Members)claims+=member.Cold.Jobs.Count(job=>job.Site==site);
            if(claims!=1||npc.Jobs.Count(job=>job.Site==site)!=1){Gap();return;}
            if((sample!=0&&w.Tick-sample>90)||
               (machineGeneration is not null&&!ReferenceEquals(machineGeneration,machine)))Gap();
            sample=w.Tick;machineGeneration=machine;
            float raw=machine.Inputs[0].Count+machine.Inputs[0].Level;
            if(!float.IsFinite(raw)||raw<0){End("invalid raw input witness");return;}
            if(product.Count!=0&&worked==0){End("output already present without verified work");return;}
            if(raw<=0&&worked==0){End("no physical input; no new cycle can be witnessed");return;}
            bool sleeping=CarrySystem.Asleep(c,i);
            bool exactWork=!sleeping&&npc.Operating&&machine.Operators==1&&
                npc.Running is {Row:TaskType.OperateMachinery,Site:var chosen}&&chosen==site&&
                npc.Running?.Source.ToString()=="Job";
            if(sleeping)
            {
                if(woke!=0){Gap();return;}
                if(machine.Operators!=0)return;
                if(++sleepSamples==2){asleep=w.Tick;best=Math.Max(best,1);log($"NATIVE_SHIFT052_SLEEP tick={asleep} raw={raw:R}");}
                return;
            }
            if(asleep!=0&&woke==0){woke=w.Tick;best=Math.Max(best,2);log($"NATIVE_SHIFT052_WAKE tick={woke}");}
            else if(asleep==0)sleepSamples=0;
            if(woke==0)return;
            if(worked==0&&exactWork)
            {
                worked=w.Tick;startedRaw=raw;best=Math.Max(best,3);
                log($"NATIVE_SHIFT052_WORK tick={worked} raw={raw:R}");
            }
            else if(worked!=0&&!exactWork)
            {End("same native work cycle ceased before confirmed output");return;}
            if(worked!=0&&product.Count>0)
            {
                if(product.Count==1&&raw<startedRaw)best=4;
                End(product.Count==1&&raw<startedRaw?"exclusive native production witnessed":"unexpected output or no witnessed input consumption",
                    product.Count==1&&raw<startedRaw);
            }
        }
    }
}
