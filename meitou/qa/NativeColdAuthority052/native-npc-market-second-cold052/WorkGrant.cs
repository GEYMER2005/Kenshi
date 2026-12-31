#if LEB_NPC_WORK_COLD_QA
using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Meitou.Data;
using Meitou.Data.Fcs;
using Meitou.Data.Gameplay;
using Meitou.Data.Gameplay.Ai;
using Meitou.Data.Gameplay.Construction;
using Meitou.Data.Save;
using Meitou.Data.World;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Factions;
using Meitou.Simulation.Population;
using Meitou.Simulation.Production;
using Meitou.Simulation.Saving;

internal sealed class WorkGrant:IModSaveData
{
    internal const string Mod="private-npc-work-cold";
    internal sealed record Row(ulong Actor,string Character,string Template,string Owner,string Town,string Site,string Building,string Role,string Package,float X,float Y,float Z);
    internal sealed record Payload(Guid Epoch,ulong Seed,long CaptureTick,Row[] Rows,RawCertificate[] Raw);
    internal sealed record Permit(Guid Epoch,string NativeSeal,string PayloadHash);
    Payload? data;SaveGame? boundDisk;bool spent,rawIssued;
    static string Hash(byte[] bytes)=>Convert.ToHexString(SHA256.HashData(bytes));
    public void Write(Stream stream){if(data==null||spent)throw new InvalidOperationException("No captured authority");JsonSerializer.Serialize(stream,data);}
    public void Read(Stream stream){if(data!=null||spent||!stream.CanSeek||stream.Length is <1 or >32768)throw new InvalidDataException("Invalid one-use authority");data=JsonSerializer.Deserialize<Payload>(stream)??throw new InvalidDataException("No authority");}
    internal static string NativeSeal(string path){using var h=IncrementalHash.CreateHash(HashAlgorithmName.SHA256);foreach(var file in Directory.GetFiles(path,"*",SearchOption.AllDirectories).Order(StringComparer.Ordinal)){var rel=Path.GetRelativePath(path,file).Replace('\\','/');if(rel==SaveFolder.ModDataName(Mod).Replace('\\','/'))continue;h.AppendData(Encoding.UTF8.GetBytes(rel+"\0"));h.AppendData(SHA256.HashData(File.ReadAllBytes(file)));}return Convert.ToHexString(h.GetHashAndReset());}
    static string? Role(PopulationData pd,GameDatabase db,Squad squad,CharacterCold c,int hour,out string package)
    {
        package="";
        if(db.Find(c.RecordId) is not {Type:FcsRecordType.Character} actorRecord||actorRecord.GetInt("NPC class",(int)FundamentalType.Military)!=(int)FundamentalType.Civilian||db.Find(squad.TemplateId) is not {Type:FcsRecordType.SquadTemplate} record)return null;
        var template=SquadTemplate.From(record);
        if(template.Leader?.Id!=c.RecordId||template.Faction!=pd.FactionRecord(c.Faction).Id)return null;
        var packages=pd.Ai.Packages(template);
        if(packages.Count!=1)return null;
        var p=packages[0].Package;var rows=p.Goals(AiRole.Leader).Where(g=>g.Task.Type==TaskType.AutoLabouringMines).Take(2).ToArray();
        if(rows is not [var goal]||goal.Task.Priority!=TaskPriority.NonUrgent||goal.Task.Target!=TaskTargetType.Specific||goal.Task.Ending!=TaskEndEvent.Nothing||!goal.InWindow(hour)||!float.IsFinite(goal.Weight)||goal.Weight<=0||squad.Ai?.Current is {} current&&current.Id!=p.Id)return null;
        package=p.Id;return goal.Task.Id;
    }
    static bool Lawful(World world,CharacterId id,CharacterCold c,Squad s)
        =>world.Settings.Server==null&&!id.IsNone&&world.Characters.IsAlive(id)&&c is {IsPlayer:false,NpcClass:FundamentalType.Civilian,InCombat:false,Fleeing:false,IsImprisoned:false,SlaveOwner:<0,SlaveState:0,Animal:null}&&c.Medical is not ({Dead:true} or {Incapacitated:true})&&c.Faction==s.Faction&&s.Members.Count==1&&s.Members[0]==id&&s.Leader==id&&c.Jobs.Count==0&&c.OrderQueue.Count==0&&c.Carrying.IsNone&&c.CarriedBy.IsNone;
    static (TownSite Town,TownBuilding Site,Machine Machine)? Site(World w,PopulationData pd,ProductionSystem prod,string key,int owner)
    {
        var rows=pd.Sites.SelectMany(t=>t.Buildings.Where(b=>b.Key==key).Select(b=>(Town:t,Site:b))).Take(2).ToArray();
        if(rows is not [var x]||pd.FactionOfSite(x.Town.Index)!=owner||x.Site.Destroyed||x.Site.InsideOf!=null||x.Site.Function is not (MachineData.MineFunction or MachineData.RefineryFunction))return null;
        var matches=w.Machines.All.Where(m=>prod.TownGoods(m.Site) is {} g&&g.Building==key&&g.Owner==owner&&g.RecordId==x.Site.BuildingId&&g.Position==x.Site.Position&&g.StandsIn==null&&ReferenceEquals(w.Machines.Find(m.Site),m)).Take(2).ToArray();
        if(matches is not [var machine]||machine.Data.Id!=x.Site.BuildingId||machine.Position!=x.Site.Position||machine.Data.IsAutomatic||machine.Data.MaxOperators!=1)return null;return(x.Town,x.Site,machine);
    }
    internal static WorkGrant Capture(World w,PopulationData pd,GameDatabase db,ProductionSystem prod,Guid epoch,RawCertificate[] raw)
    {
        if(w.Tick<=0||epoch==Guid.Empty||w.Walkability is not OpenGroundWalkability)throw new InvalidOperationException("Detached QA only");
        List<Row> rows=[];
        foreach(var s in w.Squads.All.Where(s=>s.AssignedWork!=null))
        {
            var id=s.Leader;var c=id.IsNone?null:w.Characters.Cold(id.Slot);
            if(c==null||!Lawful(w,id,c,s)||c.LastingId.IsNone||w.LastingIds.Find(c.LastingId)!=id||Role(pd,db,s,c,w.Hour,out string package) is not {} role||Site(w,pd,prod,s.AssignedWork!,s.Faction) is not {} site||s.Town!=site.Town.Index)throw new InvalidOperationException("Unproved native warm work authority");
            var p=site.Site.Position;
            rows.Add(new(c.LastingId.Value,c.RecordId,s.TemplateId,pd.FactionRecord(c.Faction).Id,site.Town.InstanceId,site.Site.Key,site.Site.BuildingId,role,package,p.X,p.Y,p.Z));
        }
        if(rows.Count is <1 or >16||rows.Select(r=>r.Actor).Distinct().Count()!=rows.Count||rows.Select(r=>r.Site).Distinct().Count()!=rows.Count)throw new InvalidOperationException("Ambiguous native work authority");
        if(raw.Length!=2||raw.Any(c=>c.AfterTick>=w.Tick||c.AfterTick!=c.BeforeTick+1||c.CountBefore!=0||c.CountAfter!=1||c.PriorProgress<=0||!rows.Any(r=>r.Actor==c.Actor&&prod.TownGoods(c.Source)?.Building==r.Site)||w.Machines.Find(c.Source)?.Output is not {Count:1} o||o.Recipe.Item!=c.Sku))throw new InvalidOperationException("No exact warm replenishment witnesses");
        return new(){data=new(epoch,w.Seed,w.Tick,rows.OrderBy(r=>r.Actor).ToArray(),raw)};
    }
    internal byte[] Frame(out string hash)
    {
        using var payload=new MemoryStream();Write(payload);byte[] bytes=payload.ToArray();hash=Hash(bytes);using var frame=new MemoryStream();using(var b=new BinaryWriter(frame,Encoding.UTF8,true)){b.Write(0x444D544Du);b.Write(1);b.Write(1);b.Write("work-links");b.Write(bytes.Length);b.Write(bytes);}return frame.ToArray();
    }
    internal static WorkGrant? Open(SaveGame disk,Permit permit,string nativeSeal)
    {
        if(nativeSeal!=permit.NativeSeal||!disk.ModData.TryGetValue(Mod,out var frame))return null;
        try{using var f=new BinaryReader(new MemoryStream(frame),Encoding.UTF8);if(f.ReadUInt32()!=0x444D544Du||f.ReadInt32()!=1||f.ReadInt32()!=1||f.ReadString()!="work-links")return null;int n=f.ReadInt32();if(n is <1 or >32768||n!=f.BaseStream.Length-f.BaseStream.Position)return null;byte[] bytes=f.ReadBytes(n);if(Hash(bytes)!=permit.PayloadHash)return null;var g=new WorkGrant();g.Read(new MemoryStream(bytes));var d=g.data!;if(d.Epoch!=permit.Epoch||d.CaptureTick<=0||d.Rows is not {Length:>=1 and <=16}||d.Rows.Any(r=>r is null||r.Actor==0||string.IsNullOrWhiteSpace(r.Site)||!float.IsFinite(r.X)||!float.IsFinite(r.Y)||!float.IsFinite(r.Z))||d.Rows.Select(r=>r.Actor).Distinct().Count()!=d.Rows.Length||d.Rows.Select(r=>r.Site).Distinct().Count()!=d.Rows.Length)return null;if(d.Raw is not {Length:2}||d.Raw.Any(r=>r is null||r.AfterTick>=d.CaptureTick||r.AfterTick!=r.BeforeTick+1||r.CountBefore!=0||r.CountAfter!=1)||d.Raw.Select(r=>r.Source).Distinct().Count()!=d.Raw.Length)return null;g.boundDisk=disk;return g;}catch(InvalidDataException){return null;}catch(JsonException){return null;}catch(EndOfStreamException){return null;}
    }
    internal RawAuthority Raw(){if(!spent||data==null||rawIssued)throw new InvalidOperationException("No fresh raw authority");rawIssued=true;return new(data.Raw.ToArray());}
    internal bool Restore(World w,PopulationData pd,GameDatabase db,ProductionSystem prod,SaveGame disk,LoadedSave loaded)
    {
        if(spent||data==null||!ReferenceEquals(boundDisk,disk)||data.Seed!=w.Seed||!ReferenceEquals(loaded.Source,disk)||w.Tick>480||w.Walkability is not OpenGroundWalkability)return false;
        var lastings=SaveLastingIds.Read(disk.LastingIds!);if(lastings is not {} lasting)return false;
        List<(Squad Squad,string Site)> staged=[];
        foreach(var r in data.Rows)
        {
            var id=w.LastingIds.Find(new(r.Actor));if(id.IsNone||w.Characters.Cold(id.Slot) is not {} c||w.Squads.Find(c.SquadId) is not {} s||!Lawful(w,id,c,s)||c.LastingId.Value!=r.Actor||c.RecordId!=r.Character||s.TemplateId!=r.Template||pd.FactionRecord(c.Faction).Id!=r.Owner||s.AssignedWork!=null||c.Operating||c.Ai?.WorkPost is {} post&&post.Key!=r.Site||c.Ai?.WorkOperate is {} op&&op.Key!=r.Site||Role(pd,db,s,c,w.Hour,out string package)!=r.Role||package!=r.Package||Site(w,pd,prod,r.Site,c.Faction) is not {} venue||venue.Town.InstanceId!=r.Town||venue.Site.BuildingId!=r.Building||venue.Site.Position!=new Vector3(r.X,r.Y,r.Z)||s.Town!=venue.Town.Index)return false;
            var saved=lasting.Entries.Where(x=>x.Id==r.Actor).Take(2).ToArray();
            if(saved is not [var entry]||disk.Characters.Where(x=>x.Handle==entry.Hand).Take(2).ToArray() is not [var member]||member.RecordId!=r.Character||member.Platoon.SquadTemplate!=r.Template||member.Platoon.FactionId!=r.Owner||!ReferenceEquals(c.Save?.Source,member))return false;
            staged.Add((s,r.Site));
        }
        if(staged.Select(x=>x.Squad).Distinct().Count()!=staged.Count)return false;
        spent=true;foreach(var row in staged)row.Squad.AssignedWork=row.Site;return true;
    }
}
#endif
