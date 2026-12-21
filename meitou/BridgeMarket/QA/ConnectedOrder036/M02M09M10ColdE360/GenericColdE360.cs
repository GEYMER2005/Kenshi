using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Numerics;
using System.Security.Cryptography;
using HarmonyLib;
using Meitou.Data.World;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Factions;
using Meitou.Simulation.Population;
using Meitou.Simulation.Trading;

public sealed class GenericColdE360Mod : IMod
{
    const string SimSha="4EA90498D706E1F70B3BE9B1BCA4810A7F1EC128B5EB84952F02FCA3F6AF6BB2";
    static readonly Guid SimMvid=new("ec561ac0-7cf5-4313-be08-6a54269faf35");
    const BindingFlags Meta=BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance|BindingFlags.Static;
    const long Limit=60_000;
    const string SealSha="A2890CF75A77C342946BFDAD408EE1CEF5F37208D7497E56AC78C3FD66CE6FE0";
    const string QaMarker="BRIDGE-MARKET-QA/1";
    const string CloneMarker="BRIDGE-M10-E360-COLD-OBSERVER/1 "+SealSha;
    const string CanonicalQaRoot=@"D:\Kenshi-Dot-QA-Market036-1219";
    const int Cap=24;
    static Host? host;
    public void Initialize(ModContext ctx)
    {
        try
        {
            if(Environment.GetEnvironmentVariable("BRIDGE_TZ06_GENERIC_E360")!="read-only-native-sector-cold-e360-v1")
            {ctx.Log("GENBIRTH disabled: separate cold E360 QA mode required");return;}
            if(host is not null)throw new InvalidOperationException("duplicate registration");
            var seal=SealedSlot.Create();
            seal.Verify();
            var sim=typeof(PopulationSystem).Assembly;
            if(sim.ManifestModule.ModuleVersionId!=SimMvid||string.IsNullOrEmpty(sim.Location)||
               !string.Equals(Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(sim.Location))),SimSha,StringComparison.Ordinal))
               throw new InvalidOperationException("simulation binary pin");
            var candidate=new Host(ctx.Harmony,ctx.Log,seal);
            candidate.VerifyInitial();
            ctx.AddSystem("qa-read-only-generic-cold-e360-birth",_=>new Reader(candidate),SystemAnchor.End);
            host=candidate;
            candidate.Install();
        }
        catch(Exception e)
        {
            host=null;
            ctx.LogError("GENBIRTH disabled: "+e.GetType().Name+" "+e.Message);
        }
    }

    sealed class SealedSlot(string root,string lane,string profile,string slot,Dictionary<string,string> expected)
    {
        static readonly StringComparison Comparison=OperatingSystem.IsWindows()?StringComparison.OrdinalIgnoreCase:StringComparison.Ordinal;
        static readonly StringComparer Comparer=OperatingSystem.IsWindows()?StringComparer.OrdinalIgnoreCase:StringComparer.Ordinal;
        public readonly string Slot=slot;
        static string Normal(string? p)
        {
            if(string.IsNullOrEmpty(p)||!Path.IsPathFullyQualified(p))throw new InvalidOperationException("not absolute QA path");
            return Path.TrimEndingDirectorySeparator(Path.GetFullPath(p));
        }
        static void NoLink(string p,bool directory)
        {
            var a=File.GetAttributes(p);
            if(a.HasFlag(FileAttributes.ReparsePoint)||a.HasFlag(FileAttributes.Directory)!=directory)
                throw new InvalidOperationException("linked or wrong-kind QA path");
        }
        static void Marker(string p,string value)
        {
            NoLink(p,false);
            if(new FileInfo(p).Length is <=0 or >128||File.ReadAllText(p).Trim()!=value)
                throw new InvalidOperationException("QA marker mismatch");
        }
        public static SealedSlot Create()
        {
            var qa=Normal(Environment.GetEnvironmentVariable("BRIDGE_TZ06_GENERIC_E360_ROOT"));
            if(!string.Equals(qa,Normal(CanonicalQaRoot),Comparison))
                throw new InvalidOperationException("not exact E360 QA root");
            var profile=Normal(Environment.GetEnvironmentVariable("MEITOU_DATA_DIR"));
            var lane=Normal(Path.GetDirectoryName(profile));
            if(Path.GetFileName(profile)!="profile"||
               !Path.GetFileName(lane).StartsWith("tz06-m02-e360-guarded-due-cold-birth-",StringComparison.Ordinal)||
               !string.Equals(Path.GetDirectoryName(lane),qa,Comparison))
                throw new InvalidOperationException("not exact isolated clone lane");
            var slot=Normal(Path.Combine(profile,"save","Bridge-QA-Limits"));
            if(!string.Equals(slot,Normal(Environment.GetEnvironmentVariable("BRIDGE_TZ06_GENERIC_E360_SLOT")),Comparison))
                throw new InvalidOperationException("explicit slot path mismatch");
            var argv=Environment.GetCommandLineArgs();
            var load=Array.IndexOf(argv,"--load");
            if(load<0||load+1>=argv.Length||argv.Count(x=>x=="--load")!=1||
                !string.Equals(Normal(argv[load+1]),slot,Comparison)||
                argv.Any(x=>x is "--new-game" or "--continue" or "--import" or "--reset-squad-positions" or "--sandbox" or "--terrain-sandbox" or "--duel" or "--battle" or "--no-population" or "--listen" or "--join"))
                throw new InvalidOperationException("not ordinary exact clone --load");
            using var f=typeof(GenericColdE360Mod).Assembly.GetManifestResourceStream("E360.SealedManifest")
                ??throw new InvalidOperationException("embedded seal missing");
            using var data=new MemoryStream();
            f.CopyTo(data);
            if(data.Length is <=0 or >65536||Convert.ToHexString(SHA256.HashData(data.ToArray()))!=SealSha)
                throw new InvalidOperationException("embedded seal digest mismatch");
            data.Position=0;
            using var reader=new StreamReader(data,System.Text.Encoding.UTF8,true);
            var expected=new Dictionary<string,string>(Comparer);
            while(reader.ReadLine() is {} line)
            {
                var parts=line.Split('\t');
                if(parts is not [var hash,var rel]||hash.Length!=64||!hash.All(c=>c is >= '0' and <= '9' or >= 'A' and <= 'F')||
                   rel.Length is <=0 or >256||rel.Contains('\\')||rel.Contains(':')||
                   rel.Split('/').Any(s=>s is "" or "." or "..")||!expected.TryAdd(rel,hash))
                   throw new InvalidOperationException("malformed exact slot seal");
            }
            if(expected.Count!=140||
               expected.GetValueOrDefault("quick.save")!="E360D605292EF3109B200085AD58A2C28DA84FA369612F99387E32CED83E52B4"||
               expected.GetValueOrDefault("zone/zone.46.16.zone")!="571CE4C9A1DFA897E0EC668E8034B3555170AB392E40A946D53599F3C029C02F")
                throw new InvalidOperationException("incomplete exact E360 seal");
            return new SealedSlot(qa,lane,profile,slot,expected);
        }
        public bool IsExact(string? value)=>!string.IsNullOrEmpty(value)&&Path.IsPathFullyQualified(value)&&string.Equals(Normal(value),Slot,Comparison);
        public void Verify()
        {
            foreach(var p in new[]{root,lane,profile,Path.Combine(profile,"save"),Slot})NoLink(p,true);
            Marker(Path.Combine(root,".bridge-market-qa"),QaMarker);
            Marker(Path.Combine(lane,".bridge-e360-generic-birth-qa"),CloneMarker);
            var seen=new HashSet<string>(Comparer);
            var work=new Stack<string>();
            work.Push(Slot);
            int directories=0;
            long bytes=0;
            while(work.TryPop(out var dir))
            {
                if(++directories>32)throw new InvalidOperationException("slot directory cap");
                foreach(var path in Directory.EnumerateFileSystemEntries(dir))
                {
                    var attrs=File.GetAttributes(path);
                    if(attrs.HasFlag(FileAttributes.ReparsePoint))throw new InvalidOperationException("linked slot member");
                    if(attrs.HasFlag(FileAttributes.Directory)){work.Push(path);continue;}
                    var rel=Path.GetRelativePath(Slot,path).Replace('\\','/');
                    if(!expected.TryGetValue(rel,out var hash)||!seen.Add(rel))
                       throw new InvalidOperationException("unexpected exact slot member");
                    using var file=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read);
                    bytes+=file.Length;
                    if(bytes>32L*1024*1024||Convert.ToHexString(SHA256.HashData(file))!=hash)
                       throw new InvalidOperationException("slot member digest mismatch");
                }
            }
            if(seen.Count!=expected.Count)throw new InvalidOperationException("slot seal incomplete");
        }
    }

    static void Pre(PopulationSystem __instance,World __0,object __1,object __2,out Ticket? __state)
    {
        __state=null;
        if(host is not {} h)return;
        try { __state=h.Before(__instance,__0,__1,__2); }
        catch(Exception e) { h.Stop("prefix-observation-error "+e.GetType().Name); }
    }
    static void Post(PopulationSystem __instance,World __0,object __1,object __2,bool __runOriginal,Ticket? __state)
    {
        if(__state is null||host is not {} h)return;
        try { h.After(__instance,__0,__1,__2,__runOriginal,__state); }
        catch(Exception e) { h.Stop("postfix-observation-error "+e.GetType().Name); }
    }
    static void Final(Exception? __exception,Ticket? __state)
    {
        if(host is not {} h||__state is null)return;
        try { h.Exit(__state,__exception is not null); } catch(Exception e) { h.Stop("final-observation-error "+e.GetType().Name); }
    }

    sealed class Ticket(World world,PopulationSystem pop,object wave,object plan,int site,long load,int group,
        WildSite origin,Vector2 point,int faction,string template,string leader,int planned,int[] before,HashSet<int> registry,long tick)
    {
        public readonly World World=world;
        public readonly PopulationSystem Pop=pop;
        public readonly object Wave=wave, Built=plan;
        public readonly int Site=site, Group=group, Faction=faction, Planned=planned, Thread=Environment.CurrentManagedThreadId;
        public readonly long Load=load,Tick=tick;
        public readonly WildSite Origin=origin;
        public readonly Vector2 Point=point;
        public readonly string Template=template, Leader=leader;
        public readonly int[] Before=before;
        public readonly HashSet<int> Registry=registry;
        public bool Finalized;
        public Accepted? Accepted;
    }
    sealed class Accepted(Ticket source,Squad squad,CharacterId leader)
    {
        public readonly Ticket Source=source;
        public readonly Squad Squad=squad;
        public readonly CharacterId Leader=leader;
        public CharacterCold? Cold;
        public string? LastReason;
        public Shop? Shop;
        public long Next;
        public int Logs;
        public bool Closed;
    }
    sealed class Reader(Host owner):ITickSystem,IWorldReady
    {
        public void Ready(World w,bool fromSave){try{owner.Ready(w,fromSave);}catch(Exception e){owner.Stop("ready-observation-error "+e.GetType().Name);}}
        public void SlowWorld(World w){try{owner.Observe(w);}catch(Exception e){owner.Stop("tick-observation-error "+e.GetType().Name);}}
    }

    sealed class Host
    {
        readonly Harmony harmony;
        readonly Action<string> log;
        readonly SealedSlot seal;
        readonly Type waveType,builtType;
        readonly PropertyInfo site,loadId,plans,plan,point,faction,home,grounded;
        readonly FieldInfo wildStates,stateLoadId;
        readonly MethodInfo target,nativeSpawn,nativeDrain,pre,post,final;
        readonly MethodBase[] dependencies;
        readonly List<Accepted> accepted=new();
        readonly HashSet<string> reported=new(StringComparer.Ordinal);
        World? scope;
        bool stopped;
        int materialized, relevantCallbacks, verifiedPlans, positiveStocks;
        bool readySeen;
        long readyTick;
        Ticket? pending;

        static MethodInfo Single(Type t,string name)
        {
            var a=t.GetMethods(Meta).Where(m=>m.Name==name).ToArray();
            return a is [var m]?m:throw new InvalidOperationException("method "+name);
        }
        static PropertyInfo Property(Type owner,string name,Type type)
        {
            var p=owner.GetProperty(name,Meta);
            return p is {CanRead:true}&&p.PropertyType==type&&p.GetIndexParameters().Length==0?p:throw new InvalidOperationException("property "+name);
        }
        static FieldInfo Field(Type owner,string name)
            =>owner.GetField(name,Meta)??throw new InvalidOperationException("field "+name);

        public Host(Harmony h,Action<string> logger,SealedSlot exactSeal)
        {
            harmony=h;seal=exactSeal;log=m=>{try{logger(m);}catch(Exception){stopped=true;}};
            var t=typeof(PopulationSystem);
            waveType=t.GetNestedType("BuiltWild",BindingFlags.NonPublic)??throw new InvalidOperationException("BuiltWild");
            builtType=t.GetNestedType("BuiltSquad",BindingFlags.NonPublic)??throw new InvalidOperationException("BuiltSquad");
            if(waveType.IsValueType||builtType.IsValueType)throw new InvalidOperationException("native plan ref shape");
            target=t.GetMethod("SpawnWildSquad",BindingFlags.NonPublic|BindingFlags.Instance,null,[typeof(World),waveType,builtType],null)
               ??throw new InvalidOperationException("native birth seam");
            if(!target.IsPrivate||target.ReturnType!=typeof(void))throw new InvalidOperationException("private void signature");
            nativeSpawn=Single(t,"SpawnWild");nativeDrain=Single(t,"DrainWild");
            dependencies=[nativeSpawn,nativeDrain,Single(t,"BeginWild"),Single(t,"SpawnSquad"),Single(t,"BuildSector"),
                          Single(t,"StepWild"),Single(t,"SpawnKeptWild"),Single(typeof(SquadRegistry),"Add")];
            site=Property(waveType,"Site",typeof(int));loadId=Property(waveType,"LoadId",typeof(long));
            plans=Property(waveType,"Squads",typeof(List<>).MakeGenericType(builtType));
            plan=Property(builtType,"Plan",typeof(SquadPlan));point=Property(builtType,"Position",typeof(Vector2));
            faction=Property(builtType,"Faction",typeof(int));home=Property(builtType,"Home",typeof(TownBuilding));
            grounded=Property(builtType,"Grounded",typeof(bool));
            wildStates=Field(t,"_wildStates");
            if(!wildStates.FieldType.IsArray||wildStates.FieldType.GetElementType() is not {} stateType)
               throw new InvalidOperationException("wild states shape");
            stateLoadId=Field(stateType,"LoadId");
            if(stateLoadId.FieldType!=typeof(long))throw new InvalidOperationException("native load id shape");
            pre=Single(typeof(GenericColdE360Mod),nameof(Pre));post=Single(typeof(GenericColdE360Mod),nameof(Post));
            final=Single(typeof(GenericColdE360Mod),nameof(Final));
        }

        static bool Empty(Patches? p)=>p is null||
          (p.Prefixes.Count+p.Postfixes.Count+p.Transpilers.Count+p.Finalizers.Count+
           p.InnerPrefixes.Count+p.InnerPostfixes.Count+p.InnerFinalizers.Count==0);
        bool IsMine(IReadOnlyCollection<Patch> p,MethodInfo m)
          =>p.Count==1&&p.All(x=>x.owner==harmony.Id&&x.PatchMethod==m);
        bool Exclusive()
        {
            var p=Harmony.GetPatchInfo(target);
            return p is not null&&IsMine(p.Prefixes,pre)&&IsMine(p.Postfixes,post)&&IsMine(p.Finalizers,final)&&
                p.Transpilers.Count+p.InnerPrefixes.Count+p.InnerPostfixes.Count+p.InnerFinalizers.Count==0&&
                dependencies.All(x=>Empty(Harmony.GetPatchInfo(x)));
        }
        public void VerifyInitial()
        {if(!Empty(Harmony.GetPatchInfo(target))||!dependencies.All(x=>Empty(Harmony.GetPatchInfo(x))))
          throw new InvalidOperationException("unverified native patch pipeline");}
        public void Install()
        {
            harmony.Patch(target,prefix:new HarmonyMethod(pre),postfix:new HarmonyMethod(post),finalizer:new HarmonyMethod(final));
            if(!Exclusive())throw new InvalidOperationException("patch shape");
            log($"GENBIRTH_INSTALLED qaOnly=True exactBinary={SimSha} gameUnchanged=True");
        }
        public void Ready(World w,bool fromSave)
        {
            if(readySeen){Stop("second-world-ready-outside-one-clone-lease");return;}
            readySeen=true;
            if(!fromSave||w.Start.Kind!=WorldStartKind.Load||!seal.IsExact(w.Start.SaveFolder)||
               w.Settings.Server is not null||w.Players.Seats.Count!=1)
            {Stop("not-exact-solo-cold-load");return;}
            seal.Verify();
            readyTick=w.Tick;
            scope=w;
            log($"GENBIRTH_E360_READY cold=True actualStart={w.Start.Kind} sealFiles=140 sealSHA={SealSha} readyTick={readyTick} limit={Limit} globalTraceUnused=True pairedControls=not-claimed");
        }
        public void Stop(string why)
        {
            if(stopped)return;
            stopped=true;
            var result=positiveStocks>0?"native-new-birth-with-physical-stock-observed":"unknown-no-qualified-positive-within-scope";
            log($"GENBIRTH_E360_END reason={why} relevantCallbacks={relevantCallbacks} verifiedPlans={verifiedPlans} provisional={accepted.Count} joined={materialized} positiveStockSamples={positiveStocks} result={result} pairedControls=not-claimed");
        }
        void Note(string reason)
        {if(reported.Count<32&&reported.Add(reason))log("GENBIRTH_REFUSED "+reason);}
        bool Same(World w,PopulationSystem pop)
          =>!stopped&&ReferenceEquals(w,scope)&&ReferenceEquals(w.SystemOf<PopulationSystem>(),pop)&&
             w.Start.Kind==WorldStartKind.Load&&seal.IsExact(w.Start.SaveFolder)&&w.Settings.Server is null&&
             w.Players.Seats.Count==1&&w.Tick>=readyTick&&w.Tick<=Limit&&pop.SpawnTrace is null;
        bool Caller()
        {
           var frames=new StackTrace(1,false).GetFrames();
           if(frames is null)return false;
           foreach(var f in frames)
           {
              var m=f.GetMethod();
              if(m?.DeclaringType!=typeof(PopulationSystem)||m==target)continue;
              return m==nativeSpawn||m==nativeDrain;
           }
           return false;
        }
        bool LoadExact(PopulationSystem pop,int index,long load)
          =>wildStates.GetValue(pop) is Array a&&index>=0&&index<a.Length&&a.GetValue(index) is {} cell&&
            stateLoadId.GetValue(cell) is long actual&&actual==load;
        static bool Painted(PopulationSystem pop,int g,Vector2 p)
        {
            if(!float.IsFinite(p.X)||!float.IsFinite(p.Y)||pop.Data.Biomes is not {} map||
                g<0||g>=map.Groups.Count||!map.IsPainted(p.X,p.Y))return false;
            var (cx,cz)=WeatherAreas.CellOf(p.X,p.Y);
            return map.GroupOf(cx,cz)==g;
        }
        public Ticket? Before(PopulationSystem pop,World w,object wave,object built)
        {
            if(!Same(w,pop)||w.Tick<=readyTick||accepted.Count>=Cap)return null;
            if(pending is not null){Stop("reentrant-candidate-native-birth");return null;}
            if(wave.GetType()!=waveType||built.GetType()!=builtType||plan.GetValue(built) is not SquadPlan p||
               p.Template is not {HasShop:true} t)return null;
            relevantCallbacks++;
            if(!Exclusive()){Stop("foreign-or-unknown-native-patch-pipeline");return null;}
            if(!Caller()){Note("phase=prefix reason=unverified-native-caller-or-inlining");return null;}
            if(site.GetValue(wave) is not int ix||loadId.GetValue(wave) is not long load||
               !LoadExact(pop,ix,load)||ix>=pop.WildSites.Count||pop.WildSites[ix] is not {Kind:WildKind.Sector} s||
               s.Index!=ix||plans.GetValue(wave) is not IList all||all.Count>128||all.Cast<object>().Count(x=>ReferenceEquals(x,built))!=1||
               point.GetValue(built) is not Vector2 at||!Painted(pop,s.Group,at)||
               WorldLayout.ZoneOf(at.X,at.Y)!=s.Zone||faction.GetValue(built) is not int f||f<0||
               pop.Data.FactionId(f) is not {Length:>0}||home.GetValue(built) is not null||grounded.GetValue(built) is not true)
            {Note("phase=prefix reason=sector-load-plan-ground-owner-or-paint-unproved");return null;}
            var map=pop.Data.Biomes!;
            var group=map.Groups[s.Group];
            if(!(group.HomelessSpawnAmount>0)||!float.IsFinite(group.HomelessSpawnAmount)||
               !group.HomelessSpawns.Any(x=>x.Id==t.Id&&x.V0>0)){Note("phase=prefix reason=effective-positive-template-pool-unproved");return null;}
            var leaders=p.Members.Where(x=>(x.Role&SquadRole.Leader)!=0&&!x.IsAnimal).Take(2).ToArray();
            var ids=pop.WildSquadsOf(ix).Take(129).ToArray();
            var registry=w.Squads.All.Select(x=>x.Id).Take(8193).ToArray();
            if(leaders is not [var leader]||string.IsNullOrEmpty(leader.RecordId)||p.Members.Count is <=0 or >128||
               ids.Length>128||ids.Distinct().Count()!=ids.Length||registry.Length>8192||registry.Distinct().Count()!=registry.Length)
            {Note("phase=prefix reason=planned-leader-or-pre-identity-bounds");return null;}
            verifiedPlans++;
            pending=new Ticket(w,pop,wave,built,ix,load,s.Group,s,at,f,t.Id,leader.RecordId,p.Members.Count,ids,registry.ToHashSet(),w.Tick);
            return pending;
        }
        public void After(PopulationSystem pop,World w,object wave,object built,bool ran,Ticket a)
        {
            void Fail(string reason) => Note($"phase=post-native reason={reason}");
            if(!ran){Fail("original-not-run");return;}
            if(!ReferenceEquals(a,pending)||!Same(w,pop)||!Exclusive()||!ReferenceEquals(a.World,w)||!ReferenceEquals(a.Pop,pop))
            {Fail("world-ticket-or-pipeline-changed");return;}
            if(!ReferenceEquals(a.Wave,wave)||!ReferenceEquals(a.Built,built)||a.Thread!=Environment.CurrentManagedThreadId||a.Tick!=w.Tick)
            {Fail("native-args-thread-or-tick-changed");return;}
            if(!LoadExact(pop,a.Site,a.Load)||!ReferenceEquals(a.Origin,pop.WildSites[a.Site]))
            {Fail("sector-load-id-or-ref-changed");return;}
            var now=pop.WildSquadsOf(a.Site);
            if(now.Count!=a.Before.Length+1){Fail("sector-cohort-count-not-plus-one");return;}
            if(!now.Take(a.Before.Length).SequenceEqual(a.Before)){Fail("sector-cohort-prefix-changed");return;}
            var id=now[^1];
            if(a.Registry.Contains(id)){Fail("appended-id-was-already-registered");return;}
            if(w.Squads.Find(id) is not {} squad||squad.Id!=id){Fail("appended-id-not-in-native-registry");return;}
            if(squad.Restored){Fail("squad-rehydrated");return;}
            if(squad.PlatoonId!=-1||squad.Pinned||squad.HomeBuilding is not null){Fail("squad-platoon-pin-or-home");return;}
            if(squad.TemplateId!=a.Template||squad.Faction!=a.Faction){Fail("squad-owner-or-template-changed");return;}
            if(squad.Members.Count!=a.Planned){Fail($"squad-member-count actual={squad.Members.Count} planned={a.Planned}");return;}
            if(squad.Leader.IsNone||!squad.Members.Contains(squad.Leader)){Fail("leader-runtime-key-missing-or-not-a-member");return;}
            a.Accepted=new Accepted(a,squad,squad.Leader){Next=w.Tick+1};
        }
        public void Exit(Ticket a,bool threw)
        {
            if(a.Finalized)return;
            a.Finalized=true;
            if(!ReferenceEquals(pending,a)){Stop("unexpected-finalizer-ticket");return;}
            pending=null;
            if(threw||stopped||a.Accepted is not {} obs)return;
            accepted.Add(obs);
            var map=a.Pop.Data.Biomes!;
            var g=map.Groups[a.Group];
            log(FormattableString.Invariant($"GENBIRTH_PROVISIONAL phase=post-native tick={a.Tick} sector={g.Id} name={g.Name} site={a.Site} zone={a.Origin.Zone} load={a.Load} squad={obs.Squad.Id} template={a.Template} faction={a.Pop.Data.FactionId(a.Faction)} plannedLeaderRecord={a.Leader} leader=c:{obs.Leader.Slot}.{obs.Leader.Generation} members={obs.Squad.Members.Count} planXZ={a.Point.X:R},{a.Point.Y:R}"));
            a.Accepted=null;
        }
        public void Observe(World w)
        {
            if(!ReferenceEquals(scope,w)||stopped)return;
            if(w.Tick>Limit){Stop("tick-limit");return;}
            if(w.SystemOf<PopulationSystem>() is not {} pop||!Same(w,pop)||!Exclusive()){Stop("scope-or-native-seam-changed");return;}
            foreach(var o in accepted)
            {
               if(o.Closed||w.Tick<=o.Source.Tick||w.Tick<o.Next)continue;
               bool fresh=o.Cold is null;
               o.Next=w.Tick+(fresh?1:60);
               int id=o.Squad.Id;
               void Refusal(string reason,bool wait=false)
               {
                  var phase=fresh?"slow-world-materialize":"slow-world-physical";
                  if(o.LastReason!=reason||!wait)
                  {o.LastReason=reason;log($"GENBIRTH_REFUSED phase={phase} tick={w.Tick} birthTick={o.Source.Tick} squad={id} leader=c:{o.Leader.Slot}.{o.Leader.Generation} reason={reason}");}
                  if(!wait)o.Closed=true;
               }
               if(!ReferenceEquals(w.Squads.Find(id),o.Squad)){Refusal("provisional-squad-removed-or-replaced");continue;}
               if(o.Squad.TemplateId!=o.Source.Template||o.Squad.Faction!=o.Source.Faction||o.Squad.Restored||
                  o.Squad.PlatoonId!=-1||o.Squad.Pinned||o.Squad.HomeBuilding is not null)
               {Refusal("provisional-squad-provenance-diverged");continue;}
               if(o.Squad.Leader!=o.Leader||!o.Squad.Members.Contains(o.Leader))
               {Refusal("provisional-leader-key-changed");continue;}
               if(!w.Characters.TryResolveNext(o.Leader,out int slot))
               {Refusal("leader-next-not-resolved",fresh&&w.Tick-o.Source.Tick<=120);continue;}
               if(!w.Characters.IsAlive(o.Leader))
               {Refusal("leader-previous-not-alive-or-not-published",fresh&&w.Tick-o.Source.Tick<=120);continue;}
               if(w.Characters.Cold(slot) is not {} cold)
               {Refusal("leader-cold-unavailable",fresh&&w.Tick-o.Source.Tick<=120);continue;}
               if(cold.DiedTick>=0||cold.Medical?.Dead==true||cold.SquadId!=id||cold.Faction!=o.Source.Faction||
                   cold.IsPlayer||cold.RecordId!=o.Source.Leader)
               {Refusal("resolved-leader-dead-owner-record-or-backref-diverged");continue;}
               if(cold.LastingId.Value!=0&&w.LastingIds.Find(cold.LastingId)!=o.Leader)
               {Refusal("lasting-id-not-resolving");continue;}
               var p=w.Characters.Next[slot].Position;
               if(fresh)
               {
                  if(w.Tick-o.Source.Tick>120){Refusal("leader-publish-window-expired");continue;}
                  if(WorldLayout.ZoneOf(p.X,p.Z)!=o.Source.Origin.Zone||!Painted(pop,o.Source.Group,new Vector2(p.X,p.Z)))
                  {Refusal("materialized-leader-source-cell-unproved");continue;}
                  o.Cold=cold;materialized++;
                  log(FormattableString.Invariant($"GENBIRTH_NATIVE phase=slow-world-materialized tick={w.Tick} birthTick={o.Source.Tick} squad={id} template={o.Source.Template} faction={pop.Data.FactionId(o.Source.Faction)} leaderRecord={cold.RecordId} leader=c:{o.Leader.Slot}.{o.Leader.Generation} stable={(cold.LastingId.Value==0?"unknown":cold.LastingId.Value.ToString())} leaderXZ={p.X:R},{p.Z:R}"));
                  o.Next=w.Tick+1;
                  continue;
               }
               if(!ReferenceEquals(cold,o.Cold)){Refusal("pinned-leader-cold-ref-replaced");continue;}
               if(o.Shop is not null&&!ReferenceEquals(o.Shop,o.Squad.Shop)){Refusal("exact-shop-ref-replaced");continue;}
               if(w.ActiveZones?.Contains(WorldLayout.ZoneOf(p.X,p.Z))!=true||
                    o.Squad.Shop is not {Building:null} shop||
                    w.Squads.All.Count(s=>ReferenceEquals(s.Shop,shop))!=1)
               {if(w.Tick-o.Source.Tick>1200){o.Closed=true;log($"GENBIRTH_PHYSICAL_UNPROVED tick={w.Tick} squad={id} reason=no-exact-active-shop");}continue;}
               o.Shop=shop;
               var items=shop.Stock.Items.Take(257).ToArray();
               if(items.Length>256||items.Any(x=>x.Quantity<=0||string.IsNullOrEmpty(x.Record)))
               {o.Closed=true;log($"GENBIRTH_PHYSICAL_UNPROVED tick={w.Tick} squad={id} reason=no-bounded-exact-stock");continue;}
               if(items.Length>0)positiveStocks++;
               log(FormattableString.Invariant($"GENBIRTH_PHYSICAL phase=slow-world-physical tick={w.Tick} birthTick={o.Source.Tick} squad={id} storage=native-shop-root cells={items.Length} qty={items.Sum(x=>(long)x.Quantity)} stable={(cold.LastingId.Value==0?"unknown":cold.LastingId.Value.ToString())} leaderXZ={p.X:R},{p.Z:R} route=unclaimed commerce=unclaimed"));
               if(items.Length>0){Stop("first-qualified-new-native-merchant-with-physical-root-stock");return;}
               if(++o.Logs>=4)o.Closed=true;
            }
        }
    }
}
