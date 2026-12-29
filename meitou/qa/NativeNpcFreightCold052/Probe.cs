using System;
using System.IO;
using System.Globalization;
using System.Linq;
using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Meitou.Data.Save;
using Meitou.Data.World;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Items;
using Meitou.Simulation.Factions;

namespace LebNpcFreightCold052;
public sealed class Probe : IMod
{
    const string Lab=@"D:\Kenshi-LEB-Test", Actor="1833-gamedata.base", Owner="defaultEmpireFactionSID", Sku="1015-gamedata.base";
    const string Seed="6F8B9E106DA372524DC5C37CB2FAD5A7ACE7D8B64C3B98088944AAFD0B648DB3";
    const ulong Durable=1259756148920156161UL;
    static string? Env(string k)=>Environment.GetEnvironmentVariable("LEB052_NPC_COLD_"+k);
    static bool Plain(string p)=>(File.GetAttributes(p)&FileAttributes.ReparsePoint)==0;
    static string FileSha(string p){using var stream=File.OpenRead(p);return Convert.ToHexString(SHA256.HashData(stream));}
    static string Digest(string input)=>Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(input)));
    static void CheckTree(string root)
    {
        foreach(string child in Directory.EnumerateFileSystemEntries(root)){
            if(!Plain(child))throw new IOException("redirected save entry");
            if(Directory.Exists(child))CheckTree(child);
        }
    }

    public void Initialize(ModContext ctx)
    {
        if(Env("OPT")!="EXACT-QA-NPC-RUM-TWO-READ-ONLY"||Env("PHASE") is not ("watch" or "cold" or "annex" or "exterior" or "bakery")||
           Environment.GetEnvironmentVariable("MEITOU_DATA_DIR") is not {} raw)return;
        try{
            bool cold=Env("PHASE")=="cold",annex=Env("PHASE") is "annex" or "exterior",exterior=Env("PHASE")=="exterior",bakery=Env("PHASE")=="bakery";
            string profile=Path.TrimEndingDirectorySeparator(Path.GetFullPath(raw));
            string run=Path.GetDirectoryName(profile)!;
            if(Path.GetDirectoryName(run)!=Lab||!Regex.IsMatch(Path.GetFileName(run),@"^NpcFreightCold052-Run-[0-9]{8}-[0-9]{9}-(watch|cold|annex|exterior|bakery)$")||
               Path.GetFileName(profile)!="profile"||Environment.ProcessPath is not {} exe||
               !exe.StartsWith(Path.Combine(run,"client")+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase)||
               !new[]{Lab,run,profile,Path.Combine(run,"client"),exe}.All(Plain))return;
            if(annex&&!AnnexCheck.Assets(Path.Combine(run,"game")))return;
            if(bakery&&!MarketPortal.Assets(Path.Combine(run,"game")))return;
            string slot=Path.Combine(profile,"save",cold?"Bridge-QA-Freight052-PostMotion":"Bridge-QA-Freight052");
            if(!Plain(Path.GetDirectoryName(slot)!)||!Plain(slot))return;
            CheckTree(slot);
            string quick=FileSha(Path.Combine(slot,"quick.save"));
            if(quick!=(cold?Env("QUICK"):Seed)||!Regex.IsMatch(quick,"^[A-F0-9]{64}$"))return;
            var disk=SaveGame.Load(slot);
            var people=disk.Characters.Where(c=>c.RecordId==Actor&&c.OwnerFactionId==Owner&&c.Platoon.FactionId==Owner&&
                c.Platoon.Characters.Count==1&&c.Inventory is not null&&c.Platoon.File is not null)
                .Select(c=>(Actor:c,Rows:SaveInventory.Read(c.Platoon.File!,c.Inventory!).Where(x=>x.BaseId==Sku)
                    .OrderBy(x=>x.X).ThenBy(x=>x.Y).ToArray()))
                .Where(x=>x.Rows.Length==2&&x.Rows.Select(i=>(i.Section,i.X,i.Y)).SequenceEqual(new[]{("main",0,2),("main",5,0)})).Take(2).ToArray();
            if(disk.Problems.Count!=0||disk.RejectedFiles.Count!=0||people is not [var person]||
               person.Rows.Any(x=>x.Quantity!=1||x.Quality!=1||x.Charges!=1||x.Death||x.Unique||x.Lock is not null||
                  !string.IsNullOrEmpty(x.StolenFrom)||x.Contents is {Count:>0})||
               !CustodyGate.Finite(person.Actor.Position))return;
            string projection=Digest(string.Join("\n",person.Rows.Select(x=>Variant(x.BaseId,x.MaterialId,x.CompanyId,x.ColourId,
                x.ModTag,x.Level,x.Quality,x.Crafter,x.CrafterClan,x.CrafterPlayers,x.Uniform,x.ItemFunction,x.Section,x.X,x.Y,x.Quantity,x.Charges))));
            if(cold&&(projection!=Env("VARIANT")||Env("LIVE") is not {} full||!Regex.IsMatch(full,@"^[A-F0-9]{64}$")))return;
            var p=person.Actor.Position;
            if(cold)
            {
                static float Coord(string k)=>float.TryParse(Env(k),NumberStyles.Float,CultureInfo.InvariantCulture,out float x)?x:float.NaN;
                var cut=new Vector3(Coord("X"),Coord("Y"),Coord("Z"));
                if(!CustodyGate.ColdAnchor(cut,p)||!CustodyGate.Cut(new(54573.793f,1093.1307f,-94795.984f),cut,cut,true))return;
            }
            ctx.Log(FormattableString.Invariant($"NPC_FREIGHT_COLD052_DISK phase={Env("PHASE")} quick={quick} variant={projection} x={p.X:R} y={p.Y:R} z={p.Z:R} readOnly=True"));
            ctx.AddSystem("leb-npc-freight-second-cold-read",_=>new Watch(ctx.Log,slot,cold,p,projection,annex,exterior,bakery),SystemAnchor.End);
        }catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException)
        {ctx.Log("NPC_FREIGHT_COLD052_REFUSED exact archive unavailable");}
    }
    static string Variant(string sku,string? material,string? company,string? colour,string? mod,int level,float quality,
        string? crafter,string? clan,string? players,string? uniform,int function,string section,int x,int y,int qty,float charges)=>
        JsonSerializer.Serialize(new{sku,material=material??"",company=company??"",colour=colour??"",mod=mod??"",level,quality,
            crafter=crafter??"",clan=clan??"",players=players??"",uniform=uniform??"",function,section,x,y,qty,charges});

    sealed class Watch(Action<string> log,string slot,bool cold,Vector3 anchor,string projection,bool annex,bool exterior,bool bakery):IWorldReady
    {
        bool enabled;
        AnnexCheck? route;
        MarketPortal? market;
        long next,first=-1,readyAt=-1;
        Vector3 prior;
        float maxXz;
        int validSamples;
        string? lastBind;
        long nextCensus,nextArchiveCensus;
        string? liveDigest;
        public void Ready(World w,bool fromSave)=>enabled=fromSave&&w.Settings.Server is null&&w.Players.Seats.Count==1&&
            string.Equals(w.Start.SaveFolder,slot,StringComparison.OrdinalIgnoreCase);
        void Stop(string reason){enabled=false;route?.Dispose();market?.Dispose();log("NPC_FREIGHT_COLD052_STOP "+reason);}
        public void SlowWorld(World w)
        {
            if(!enabled||w.Tick<next)return;
            next=w.Tick+30;
            if(annex&&((readyAt<0&&w.Tick>1800)||(readyAt>=0&&w.Tick-readyAt>4500))){Stop(readyAt<0?"annex native readiness not reached within paced tick budget":"annex route observation exhausted");return;}
            if(!annex&&w.Tick>4500){Stop(FormattableString.Invariant($"bounded no stationary qualifying motion or continuous loaded custody reason={(first<0?lastBind:maxXz>25?"moved-without-qualified-settle":"no-qualifying-displacement")} first={first} samples={validSamples} maxXz={maxXz:R}"));return;}
            var id=new LastingId(Durable);var handle=w.LastingIds.Find(id);
            bool resolved=w.Characters.TryResolveNext(handle,out int i);
            var candidate=resolved?w.Characters.Cold(i):null;
            var squad=candidate is not null?w.Squads.Find(candidate.SquadId):null;
            var p=squad is not null?w.Platoons.Find(squad.PlatoonId):null;
            var population=w.SystemOf<Meitou.Simulation.Population.PopulationSystem>()?.Data;
            string bind=handle.IsNone?"stable-id-not-resolved":!resolved?"stable-handle-not-live":
                candidate is null?"native-cold-record-missing":
                (candidate.IsPlayer||candidate.RecordId!=Actor||candidate.LastingId!=id)?"foreign-live-record":
                population is null?"native-population-unavailable":
                population.FactionId(candidate.Faction)!=Owner?"foreign-native-owner":
                !w.Characters.IsAlive(handle)?"exact-carrier-not-alive":
                candidate.Inventory is null?"exact-carrier-no-inventory":
                (squad is null||squad.Leader!=handle||squad.Members.Count!=1)?"exact-carrier-roster-mismatch":
                (p is null||p.State!=PlatoonState.Loaded||p.SquadId!=squad.Id)?"exact-platoon-not-loaded":"bound";
            if(lastBind!=bind||w.Tick>=nextCensus)
            {
                lastBind=bind;nextCensus=w.Tick+600;
                var nearby=w.Squads.All.SelectMany(q=>q.Members).Distinct().Where(x=>w.Characters.TryResolveNext(x,out int slotIndex)&&
                    w.Characters.Cold(slotIndex) is {IsPlayer:false,RecordId:Actor}&&
                    Vector3.Distance(w.Characters.Next[slotIndex].Position,anchor)<=250).Take(5).ToArray();
                var archived=w.Platoons.All.Where(q=>q.State==PlatoonState.Unloaded&&q.Stored is not null)
                    .Count(q=>q.Stored!.Members.Any(m=>m.Cold.LastingId==id));
                log($"NPC_FREIGHT_COLD052_BIND tick={w.Tick} result={bind} resolved={resolved} candidate={handle} nearSameRecordCapped={nearby.Length} exactStoredUnloaded={archived} readOnly=True");
            }
            if(annex&&w.Tick>=nextArchiveCensus)
            {
                nextArchiveCensus=w.Tick+600;
                var all=w.Platoons.All.ToArray();
                var saved=all.Where(q=>q.Saved?.Members.Any(m=>m.Source is { RecordId:Actor,OwnerFactionId:Owner,Instance.Id:"8--INGAME" })==true).Take(2).ToArray();
                string exactSource=saved.Length==1?$"{saved[0].Id}:{saved[0].State}":saved.Length==0?"absent":"ambiguous";
                string Zone(float x,float z)
                {
                    var q=WorldLayout.ZoneOf(x,z);
                    return $"{q}:{w.RequestedZones?.Contains(q)==true}/{w.LoadedZones?.Contains(q)==true}/{w.ActiveZones?.Contains(q)==true}/{w.Walkability.AwaitsMesh(x,z)}";
                }
                log($"NPC_ANNEX052_RESTORE tick={w.Tick} exactSerializedLiveRegistry={exactSource} savedPlatoons={all.Count(q=>q.Saved is not null)} storedPlatoons={all.Count(q=>q.Stored is not null)} loadedPlatoons={all.Count(q=>q.State==PlatoonState.Loaded)} playerStartZone={Zone(53831.55f,-94596.984f)} carrierArchiveZone={Zone(anchor.X,anchor.Z)} annexZone={Zone(55383.7f,-94834.414f)} flags=requested/loaded/active/awaitMesh readOnly=True");
            }
            if(bind!="bound"||candidate is not {Inventory:{} bag} c||squad is null)
            {if(first>=0)Stop("loaded carrier lost: "+bind);return;}
            var at=w.Characters.Next[i].Position;
            var items=bag.All().Where(x=>x.Record==Sku).OrderBy(x=>x.X).ThenBy(x=>x.Y).ToArray();
            if(!CustodyGate.Finite(at)||squad.Money!=0||w.Player.Money!=750||
               items.Length!=2||items.Any(x=>x.Quantity!=1||x.Death||x.Unique||x.Lock is not null||x.Contents is not null||
                   !x.Mark.Equals(StolenMark.None)||x.IsLocked||x.LockedOn||x.Charges!=1||x.MaxCharges!=1||x.ChargeFraction is not null)||
               Digest(string.Join("\n",items.Select(x=>Variant(x.Record,x.MaterialId,x.CompanyId,x.ColourId,x.ModTag,x.Level,x.Quality,
                 x.Crafter,x.CrafterClan,x.CrafterPlayers,x.Uniform,(int)x.ItemFunction,x.Section,x.X,x.Y,x.Quantity,x.Charges))))!=projection)
            {Stop("cargo or purse drift");return;}
            string live=Digest(string.Join("\n",items.Select(x=>JsonSerializer.Serialize(new{x.Record,x.Section,x.X,x.Y,x.Quantity,
                x.Type,x.Tags,x.Width,x.Height,x.StackLimit,x.MaxCharges,x.Charges,x.ChargeFraction,x.LimbDamage,x.LimbWear,x.LimbStun,x.Uniform}))));
            liveDigest??=cold?Env("LIVE"):live;
            if(liveDigest!=live){Stop("live-only variant drift");return;}
            if(first<0)
            {
                if(!CustodyGate.ColdAnchor(anchor,at)){Stop("first live position differs from exact disk anchor");return;}
                first=w.Tick;prior=at;
            }
            validSamples++;
            maxXz=Math.Max(maxXz,Vector2.Distance(new(at.X,at.Z),new(anchor.X,anchor.Z)));
            if(validSamples==1||validSamples%20==0)
                log(FormattableString.Invariant($"NPC_FREIGHT_COLD052_LIVE tick={w.Tick} first={first} samples={validSamples} maxXz={maxXz:R} x={at.X:R} y={at.Y:R} z={at.Z:R} orders={c.OrderQueue.Count} combat={c.InCombat} surface={w.Walkability.IsOnSurface(at.X,at.Z,at.Y)} readOnly=True"));
            if(bakery)
            {
                market??=new MarketPortal(log);
                if(market.Observe(w,handle,c,at))enabled=false;
                return;
            }
            if(annex)
            {
                if(readyAt<0){
                    if(!AnnexCheck.ReadyMesh(w,at,exterior))return;
                    readyAt=w.Tick;
                    log($"NPC_ANNEX052_READY tick={w.Tick} nativeMesh=True exactLiveCustody=True readOnly=True");
                }
                route??=new AnnexCheck(log,exterior);
                if(route.Observe(w,handle,c,at))enabled=false;
                return;
            }
            if(cold&&w.Tick-first>=600){enabled=false;log($"NPC_FREIGHT_COLD052_PASS tick={w.Tick} stable={Durable} variant={projection} readOnly=True");return;}
            if(!cold&&w.Tick>first&&CustodyGate.Cut(anchor,prior,at,!c.InCombat&&!c.Fleeing&&
                    c.Medical is {Incapacitated:false}&&c.OrderQueue.Count==0&&w.Walkability.IsOnSurface(at.X,at.Z,at.Y)))
            {
                enabled=false;log(FormattableString.Invariant($"NPC_FREIGHT_COLD052_CUT tick={w.Tick} x={at.X:R} y={at.Y:R} z={at.Z:R} stable={Durable} variant={projection} live={liveDigest} readOnly=True"));return;
            }
            prior=at;
        }
    }
}
