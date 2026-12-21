using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using Meitou.Data.World;
using Meitou.Simulation.Production;
using System.Security.Cryptography;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Population;
using Meitou.Simulation.Items;

public sealed class M17PassiveFarm : IMod
{
    public void Initialize(ModContext ctx)
    {
        if(Environment.GetEnvironmentVariable("LEB_M17_FARM_CENSUS")!="observe")return;
        var save=Environment.GetEnvironmentVariable("LEB_M17_FARM_SAVE");
        var sha=Environment.GetEnvironmentVariable("LEB_M17_FARM_QA_SHA");
        if(save is null||!ExactQaSave(save,sha)||!Environment.GetCommandLineArgs().Contains("--no-gpu",StringComparer.Ordinal)
            ||!Environment.GetCommandLineArgs().Contains("--control-dir",StringComparer.Ordinal))return;
        var focus=Environment.GetEnvironmentVariable("LEB_M17_FARM_SITE");
        ctx.AddSystem("m17-passive-farm-census",_=>new Census(save,focus,ctx.Log),SystemAnchor.End);
    }

    static bool ExactQaSave(string save,string? sha)
    {
        if(sha is not {Length:64}||sha.Any(c=>c is not (>= '0' and <= '9' or >= 'A' and <= 'F'))||
            !Path.IsPathFullyQualified(save)||!string.Equals(save,Path.TrimEndingDirectorySeparator(Path.GetFullPath(save)),StringComparison.Ordinal)
            ||Path.GetFileName(save)!="Bridge-QA-Limits")return false;
        try{
            var slots=Directory.GetParent(save);
            var profile=slots?.Parent;
            var run=profile?.Parent;
            var root=run?.Parent;
            if(slots?.Name!="save"||profile?.Name!="profile"||run is null||root is null||
                !run.Name.StartsWith("tz06-m17-",StringComparison.Ordinal)||root.Name!="Kenshi-Dot-QA-Market036-1219")return false;
            static bool Plain(string path){
                for(string? p=path;p is not null;p=Path.GetDirectoryName(p))
                    if((File.GetAttributes(p)&FileAttributes.ReparsePoint)!=0)return false;
                return true;
            }
            var marker=Path.Combine(root.FullName,".bridge-market-qa");
            var quick=Path.Combine(save,"quick.save");
            if(!Plain(marker)||!Plain(quick)||new FileInfo(marker).Length is <1 or >64||
                File.ReadAllText(marker).Trim()!="BRIDGE-MARKET-QA/1")return false;
            using var input=File.Open(quick,FileMode.Open,FileAccess.Read,FileShare.Read);
            return input.Length is >0 and <=16777216&&Convert.ToHexString(SHA256.HashData(input))==sha;
        }catch(Exception e)when(e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException){return false;}
    }
    sealed class Census(string save,string? focus,Action<string> log):ITickSystem,IItemUseObserver
    {
        sealed record Sample(float Growth,string Status,string? Product,int? Output,int Owner,object Site,object Machine);
        readonly Dictionary<string,Sample> last=new(StringComparer.Ordinal);
        long nextTick;
        string? lastEmpty;
        string? lastRiceweedScope;
        sealed record InputEvent(World World,long Tick,string Site,int Owner,string Item,float Amount,bool Indoors,bool? WetPositive,bool TownWork);
        readonly List<InputEvent> inputEvents=new(32);
        long eventTick=-1;
        World? eventWorld;
        int omitted;
        bool Scoped(World w)=>w.Settings.Server is null&&w.Players.Seats.Count==1&&!w.PerPlayerVendorCats&&
            w.Start.Kind==WorldStartKind.Load&&string.Equals(w.Start.SaveFolder,save,
                OperatingSystem.IsWindows()?StringComparison.OrdinalIgnoreCase:StringComparison.Ordinal);
        const string TownPrefix="townwork:";
        sealed record TownBinding(string Key,string Record,int Town,int Owner,string OwnerRecord,Machine Machine);
        string? townBarrier;
        TownBinding? BindTown(World w,string key,out string barrier)
        {
            if(w.SystemOf<PopulationSystem>() is not {} p||
                w.ActiveZones is not {} active||w.LoadedZones is not {} loaded)
            {barrier="native-systems-or-zones-unknown";return null;}
            var rows=(from t in p.Data.Sites from h in t.Buildings where h.Key==key select (Town:t,Place:h)).Take(2).ToArray();
            if(rows is not [var row]){barrier=rows.Length==0?"authored-key-absent":"authored-key-ambiguous";return null;}
            var (town,place)=row;
            if(p.StatusOf(town.Index).ToString()!="Loaded"){barrier="authored-town-not-loaded";return null;}
            if(!active.Contains(place.Zone)||!loaded.Contains(place.Zone)){barrier="authored-zone-not-active-and-loaded";return null;}
            if(w.Fixtures.IsDestroyed(place)){barrier="authored-building-destroyed";return null;}
            int owner=p.Data.FactionOfSite(town.Index);
            var ownerRecord=p.Data.FactionId(owner);
            if(ownerRecord is not {Length:>0})ownerRecord="unknown";
            string machineKey=TownPrefix+key;
            if(w.Machines.Find(machineKey) is not {} m){barrier="authored-only-exact-townwork-machine-absent";return null;}
            if(m.Site!=machineKey||m.Data.Id!=place.BuildingId||m.ShopStock||w.Machines.Find(key) is not null)
            {barrier="townwork-site-record-shop-or-plain-alias-mismatch";return null;}
            if(!float.IsFinite(m.Position.X)||!float.IsFinite(place.Position.X)||!float.IsFinite(place.Position.Y)||!float.IsFinite(place.Position.Z)||!float.IsFinite(m.Position.Y)||!float.IsFinite(m.Position.Z)||
                Vector3.DistanceSquared(m.Position,place.Position)>0.25f||WorldLayout.ZoneOf(m.Position.X,m.Position.Z)!=place.Zone)
            {barrier="townwork-position-mismatch";return null;}
            if(m.Farm is null||m.Data.Farm is null){barrier="exact-machine-not-native-farm";return null;}
            barrier="bound";
            return new(key,place.BuildingId,town.Index,owner,ownerRecord,m);
        }
        static string Num(float value)=>float.IsFinite(value)?value.ToString("R",System.Globalization.CultureInfo.InvariantCulture):"unknown";
        static string WorkerEvidence(World w,TownBinding b)
        {
            int target=0,otherOwner=0,near=0,workingNear=0,pretendWithTarget=0;
            float closest=float.PositiveInfinity;
            var table=w.Characters;
            for(int i=0;i<table.Next.Length;i++)
            {
                ref readonly var h=ref table.Next[i];
                if(!h.Alive||table.Cold(i) is not {IsPlayer:false,Medical:{Dead:false,Incapacitated:false},Ai:{} a} c||
                    a.WorkOperate is not {} work||work.Key!=b.Key||work.BuildingId!=b.Record)continue;
                if(a.WorkOwner!=b.Owner){otherOwner++;continue;}
                target++;
                if(a.PretendAt is not null){pretendWithTarget++;continue;}
                var delta=h.Position-b.Machine.Position;
                float horizontal=delta.X*delta.X+delta.Z*delta.Z;
                if(!float.IsFinite(horizontal)||!float.IsFinite(delta.Y))continue;
                closest=MathF.Min(closest,MathF.Sqrt(horizontal));
                if(horizontal>36f*36f||MathF.Abs(delta.Y)>=35f||
                    w.ActiveZones?.Contains(WorldLayout.ZoneOf(h.Position.X,h.Position.Z))!=true||
                    w.LoadedZones?.Contains(WorldLayout.ZoneOf(h.Position.X,h.Position.Z))!=true)continue;
                near++;
                if(c.Operating&&a.Behaviour.ToString()=="Work"&&!c.InCombat&&!c.Fleeing&&!c.IsImprisoned)workingNear++;
            }
            return FormattableString.Invariant($"exactTownFactionWorkTargets={target} alternateWorkOwnerTargets={otherOwner} nearestNonPretendHorizontal={Num(closest)} nearNonPretend36x35={near} operatingWorkNear={workingNear} pretendAtWithExactWorkTarget={pretendWithTarget} pretendOnlyExactSite=unknown workOwnerComparedTo=townFaction machineOwner=unknown actorCausation=unknown");
        }
        void SampleTown(World w,string focusKey)
        {
            var b=BindTown(w,focusKey[TownPrefix.Length..],out string barrier);
            if(b is null||b.Machine.Farm is not {} f||!float.IsFinite(f.Growth))
            {
                if(b is not null)barrier="invalid-native-farm-state";
                last.Remove(focusKey);
                if(barrier!=townBarrier)log($"M17_NATIVE_TOWN_FARM_UNKNOWN tick={w.Tick} machineSite={focusKey} reason={barrier} stock=unknown passive=True");
                townBarrier=barrier;
                return;
            }
            townBarrier=null;
            var m=b.Machine;
            var inputs=m.Inputs.Select((x,i)=>FormattableString.Invariant($"{i}:{x.Item}:{x.Count}+{x.Level:R}"));
            var wetness=w.Weather?.At(m.Position.X,m.Position.Z)?.Wetness;
            string wet=wetness is { } v&&float.IsFinite(v)?FormattableString.Invariant($"{v:R}"):"unknown";
            bool? wetGate=m.Inputs.Length==0||m.Indoors?false:wetness is {} n&&float.IsFinite(n)?n>0:null;
            var o=m.Output;
            var s=new Sample(f.Growth,f.Status.ToString(),o?.Recipe.Item,o?.Count,b.Owner,m,m);
            bool same=last.TryGetValue(focusKey,out var prior)&&ReferenceEquals(prior.Machine,m)&&prior.Owner==b.Owner&&prior.Product==s.Product;
            string before=same?FormattableString.Invariant($"priorGrowth={prior!.Growth:R} priorStatus={prior.Status} priorOutput={prior.Output?.ToString()??"unknown"}"):"priorGrowth=unknown priorStatus=unknown priorOutput=unknown";
            log(FormattableString.Invariant($"M17_NATIVE_TOWN_FARM tick={w.Tick} kind=TownWork authoredSite={b.Key} machineSite={focusKey} nativeRecord={b.Record} town={b.Town} townFactionIndex={b.Owner} townFactionRecord={b.OwnerRecord} machineOwner=unknown machineTownSiteIndex=unknown active=True loaded=True growth={s.Growth:R} status={s.Status} inputs=[{string.Join(",",inputs)}] indoors={m.Indoors} weatherWetness={wet} nativeWetnessGate={wetGate?.ToString()??"unknown"} outputRecord={s.Product??"unknown"} outputUnits={s.Output?.ToString()??"unknown"} {before} waterProvenance=unknown rainEvent=unknown harvestCause=unknown passive=True"));
            log(FormattableString.Invariant($"M17_NATIVE_TOWN_FARM_WORK tick={w.Tick} localGameHour={w.GameHours%24:F3} machineSite={focusKey} death={Num(f.Death)} deathThreshold={Num(m.Data.Farm!.DeathThreshold)} harvestProgress={Num(f.HarvestProgress)} harvested={f.Harvested} plants={f.Plants.Length} clearProgress={Num(f.ClearProgress)} power={Num(m.Power)} health={Num(m.Health)} operators={m.Operators} {WorkerEvidence(w,b)} fieldsOnly=True noActions=True"));
            last[focusKey]=s;
        }
        public void ItemUsedUp(World w,in ItemUsed used)
        {
            // Callback is synchronous with the native draw; bind against that live tick,
            // not an object matched later by name. Exact site opt-in is required for events.
            if(focus is null||used.Kind!=ItemUseKind.MachineInput||!float.IsFinite(used.Amount)||used.Amount<=0||
                !used.User.IsNone||!string.Equals(used.Site,focus,StringComparison.Ordinal)||!Scoped(w))return;
            Machine m;
            int owner;
            bool townWork=focus.StartsWith(TownPrefix,StringComparison.Ordinal);
            if(townWork)
            {
                if(BindTown(w,focus[TownPrefix.Length..],out _) is not {} town)return;
                m=town.Machine;owner=town.Owner;
            }
            else
            {
                if(w.Buildings.Find(focus) is not {Complete:true,Destroyed:false,Stowed:false} b||b.Id!=focus||
                    w.ActiveZones?.Contains(b.Zone)!=true||w.LoadedZones?.Contains(b.Zone)!=true||
                    w.Machines.Find(focus) is not {Farm:{}} ordinary||ordinary.Site!=focus||ordinary.Data.Farm is null||ordinary.Data.Id!=b.Record||
                    w.SystemOf<PopulationSystem>()?.Data is not {} p||string.IsNullOrEmpty(p.FactionId(b.Owner)))return;
                m=ordinary;owner=b.Owner;
            }
            string item=used.Record;
            if(string.IsNullOrWhiteSpace(item)||!m.Inputs.Any(x=>x.Item==item))return;
            if(!ReferenceEquals(eventWorld,w)||eventTick!=w.Tick)
            {
                Flush(eventWorld);
                eventWorld=w;
                eventTick=w.Tick;
            }
            if(inputEvents.Count>=32){if(omitted<int.MaxValue)omitted++;return;}
            var wetness=w.Weather?.At(m.Position.X,m.Position.Z)?.Wetness;
            bool? wet=wetness is { } v&&float.IsFinite(v)?v>0:null;
            inputEvents.Add(new(w,w.Tick,focus,owner,item,used.Amount,m.Indoors,wet,townWork));
        }
        void Flush(World? w)
        {
            if(w is not null&&Scoped(w))
            {
                foreach(var e in inputEvents)
                {
                    if(!ReferenceEquals(e.World,w)||e.Tick!=eventTick)continue;
                    log(FormattableString.Invariant($"M17_NATIVE_MACHINE_INPUT tick={e.Tick} site={e.Site} kind={(e.TownWork?"TownWork":"BuildSite")} scopeFactionIndex={e.Owner} machineOwner={(e.TownWork?"unknown":e.Owner.ToString())} item={e.Item} amount={e.Amount:R} indoors={e.Indoors} wetnessPositive={e.WetPositive?.ToString()??"unknown"} attribution=native_input_stock_only waterProvenance=unknown rainEvent=unknown passive=True"));
                }
                if(omitted>0)log(FormattableString.Invariant($"M17_NATIVE_MACHINE_INPUT_UNKNOWN tick={eventTick} omitted={omitted} reason=buffer_cap passive=True"));
            }
            inputEvents.Clear();omitted=0;eventWorld=null;eventTick=-1;
        }
        public void SlowWorld(World w)
        {
            if(eventWorld is not null)Flush(ReferenceEquals(eventWorld,w)?w:null);
            if(w.Tick<300||w.Tick<nextTick||w.Settings.Server is not null||w.Players.Seats.Count!=1||w.PerPlayerVendorCats||w.Start.Kind!=WorldStartKind.Load||
                !string.Equals(w.Start.SaveFolder,save,OperatingSystem.IsWindows()?StringComparison.OrdinalIgnoreCase:StringComparison.Ordinal)||
                w.ActiveZones is not {} active||w.LoadedZones is not {} loaded||
                w.SystemOf<PopulationSystem>()?.Data is not {} population)return;
            nextTick=w.Tick+300;
            if(focus=="townwork:18.39:717-rebirth-INGAME"){
                var expectedZone=WorldLayout.ZoneOf(-62152.21f,33946.85f);
                string here=$"zoneLoaded={loaded.Contains(expectedZone)} zoneActive={active.Contains(expectedZone)} buildSite={(w.Buildings.Find("18.39:717-rebirth-INGAME") is null?"absent":"present")} exactTownWorkMachine={(w.Machines.Find(focus) is null?"absent":"present")}";
                if(lastRiceweedScope!=here){log($"M17_RICEWEED_TOWN_SCOPE tick={w.Tick} exactSite={focus} {here} passive=True");lastRiceweedScope=here;}
            }
            if(focus is not null&&focus.StartsWith(TownPrefix,StringComparison.Ordinal)){SampleTown(w,focus);return;}
            var seen=new HashSet<string>(StringComparer.Ordinal);
            int overflow=0;
            foreach(var b in w.Buildings.All)
            {
                if(focus is not null&&!string.Equals(b.Id,focus,StringComparison.Ordinal))continue;
                if(!b.Complete||b.Destroyed||b.Stowed||!active.Contains(b.Zone)||!loaded.Contains(b.Zone)||
                    !ReferenceEquals(w.Buildings.Find(b.Id),b)||w.Machines.Find(b.Id) is not {Farm:{} f} m||
                    m.Site!=b.Id||m.Data.Farm is null||m.Data.Id!=b.Record)continue;
                if(seen.Count>=48){overflow++;continue;}
                if(!seen.Add(b.Id))continue;
                var output=m.Output;
                string status=f.Status.ToString();
                bool comparable=last.TryGetValue(b.Id,out var prior)&&ReferenceEquals(prior.Site,b)&&
                    ReferenceEquals(prior.Machine,m)&&prior.Owner==b.Owner&&prior.Product==output?.Recipe.Item;
                string transition=comparable
                    ? FormattableString.Invariant($"priorGrowth={prior!.Growth:R} priorStatus={prior.Status} priorOutput={prior.Output?.ToString()??"unknown"}")
                    : "priorGrowth=unknown priorStatus=unknown priorOutput=unknown";
                if(!float.IsFinite(f.Growth)){last.Remove(b.Id);continue;}
                var water=m.Inputs.Select((x,i)=>FormattableString.Invariant($"{i}:{x.Item}:{x.Count}+{x.Level:R}")).ToArray();
                var wetness=w.Weather?.At(m.Position.X,m.Position.Z)?.Wetness;
                string wet=wetness is { } v&&float.IsFinite(v)?FormattableString.Invariant($"{v:R}"):"unknown";
                bool? nativeWetnessGate=m.Inputs.Length==0||m.Indoors?false:wetness is { } n&&float.IsFinite(n)?n>0:null;
                var owner=population.FactionId(b.Owner);
                var site=new Sample(f.Growth,status,output?.Recipe.Item,output?.Count,b.Owner,b,m);
                log(FormattableString.Invariant($"M17_NATIVE_FARM tick={w.Tick} kind=BuildSite site={b.Id} nativeRecord={b.Record} ownerIndex={b.Owner} ownerRecord={owner??"unknown"} town={b.TownSiteIndex} nativeFarm=True active=True loaded=True growth={f.Growth:R} status={status} inputs=[{string.Join(",",water)}] waterProvenance=unknown indoors={m.Indoors} weatherWetness={wet} nativeWetnessGate={nativeWetnessGate?.ToString()??"unknown"} rainEvent=unknown outputRecord={site.Product??"unknown"} outputUnits={site.Output?.ToString()??"unknown"} {transition} harvestCause=unknown passive=True"));
                last[b.Id]=site;
            }
            foreach(var vanished in last.Keys.Where(k=>!seen.Contains(k)).ToArray())last.Remove(vanished);
            string? empty=seen.Count==0?"no-exact-active-loaded-farm":overflow>0?"census-capped":null;
            if(empty!=null&&empty!=lastEmpty)log($"M17_NATIVE_FARM_UNKNOWN reason={empty} omitted={overflow} passive=True");
            lastEmpty=empty;
        }
    }
}
