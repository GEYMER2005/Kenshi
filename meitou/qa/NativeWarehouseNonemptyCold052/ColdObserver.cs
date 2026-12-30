using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Meitou.Data.Save;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Population;
using Meitou.Simulation.Production;
using static LebQa.Warehouse.NonemptyCold;
using static LebQa.Warehouse.Identity;

namespace LebQa.Warehouse;
public sealed class ColdObserver:IMod
{
    const string Lab=@"D:\Kenshi-LEB-Test";
    const string Slot="Bridge-QA-WarehouseProduct052";
    const string SdkSha="3F9F2A8A737EC02F7EE706B91A36BFBA5D0F008D1474F09755DFBCF1404B92E4";
    static readonly JsonSerializerOptions Json=new(){IncludeFields=true};
    sealed record Config(Witness Warm,string TreeSeal,string QuickSha,string[] DataFiles,string[] DataShas);
    static string Sha(string p)=>Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(p)));
    static bool Plain(string p)=>(File.GetAttributes(p)&FileAttributes.ReparsePoint)==0;
    static bool Confined(string p)
    {
        p=Path.GetFullPath(p);
        if(!p.StartsWith(Lab+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase))return false;
        while(p.Length>=Lab.Length){if(!Plain(p))return false;if(p.Equals(Lab,StringComparison.OrdinalIgnoreCase))return true;p=Path.GetDirectoryName(p)!;}
        return false;
    }
    static string Tree(string slot)
    {
        var todo=new Queue<string>();todo.Enqueue(slot);var map=new SortedDictionary<string,string>(StringComparer.Ordinal);
        while(todo.TryDequeue(out var directory))
            foreach(var path in Directory.EnumerateFileSystemEntries(directory))
            {
                if(!Confined(path))throw new InvalidDataException("redirected save member");
                if(Directory.Exists(path))todo.Enqueue(path);
                else map.Add(Path.GetRelativePath(slot,path).Replace((char)92,'/'),Sha(path));
            }
        if(!map.ContainsKey("quick.save")||map.Count<2)throw new InvalidDataException("missing save tree");
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join("\n",map.Select(x=>x.Key+":"+x.Value)))));
    }
    public void Initialize(ModContext ctx)
    {
        if(Environment.GetEnvironmentVariable("LEB052_WAREHOUSE_PRODUCT_COLD")!="READONLY-AUTHENTIC-PRODUCT")return;
        try
        {
            var profile=Path.GetFullPath(Environment.GetEnvironmentVariable("MEITOU_DATA_DIR")??"");
            var run=Path.GetDirectoryName(profile)!;
            var slot=Path.Combine(profile,"save",Slot);
            if(Path.GetFileName(profile)!="profile"||Path.GetDirectoryName(run)!=Lab||
               !Regex.IsMatch(Path.GetFileName(run),@"^WarehouseProductCold052-Run-[0-9]{8}-[0-9]{9}$")||
               !Confined(slot)||Sha(typeof(World).Assembly.Location)!=SdkSha)
                throw new InvalidDataException("cold profile or native engine");
            var configPath=Path.Combine(run,"COLD-WITNESS.json");
            if(!Confined(configPath)||new FileInfo(configPath).Length>32768)throw new InvalidDataException("config path");
            var cfg=JsonSerializer.Deserialize<Config>(File.ReadAllText(configPath),Json)??throw new InvalidDataException("config");
            var k=cfg.Warm.Site;
            if(k.Town!="18205500-LEBWarehousePorter052QA-INGAME"||k.TownRecord!="18205501-LEBWarehousePorter052QA.mod"||
               k.Owner!="18205502-LEBWarehousePorter052QA.mod"||k.Instance!="18205514-LEBWarehousePorter052QA-INGAME"||
               cfg.Warm.Product!="580-gamedata.base"||cfg.Warm.Units!=1||k.Zone.ToString()!="44.11"||k.Record!="2940-gamedata.base"||k.Width!=6||k.Height!=3||
               k.SavedPosition is not {X:56500,Y:0,Z:-93965}||k.SavedState!="18205514-LEBWarehousePorter052QA-INGAME-State"||
               cfg.TreeSeal!=Tree(slot)||Sha(Path.Combine(slot,"quick.save"))!=cfg.QuickSha)throw new InvalidDataException("scope/tree");
            var game=Path.GetFullPath(Environment.GetEnvironmentVariable("KENSHI_PATH")??"");
            if(Path.GetDirectoryName(game)!=run||Path.GetFileName(game)!="game"||cfg.DataFiles.Length!=cfg.DataShas.Length||cfg.DataFiles.Length!=4)
                throw new InvalidDataException("exact native data packet");
            Dictionary<string,string> expected=new(StringComparer.Ordinal){
                [@"LEBWarehousePorter052QA\LEBWarehousePorter052QA.mod"]="D211DE1CE1B3F49F645D6FDE17EFD30495FD017A92E8FBE1F98392EE3E48DB5A",
                [@"LEBWarehousePorter052QA\leveldata\leveldata.level"]="0802743A1BA1C4ADCFDE3E76C93C525FF286CE1E9C814D5371D0BFAFB442620C",
                [@"LEBWarehousePorter052QA\leveldata\zone.44.11.zone"]="41E851764A9402137D47F393F96B935D1A1CBEB0B6F72E4A71FA06E63F8AEDE2",
                [@"LEBWarehousePorterStart052QA\LEBWarehousePorterStart052QA.mod"]="A994C03E3D73B3EB3A274040FF845681C31D45983017131D673974492EE78A66"
            };
            if(cfg.DataFiles.Distinct(StringComparer.Ordinal).Count()!=4)throw new InvalidDataException("duplicate data pin");
            for(int i=0;i<cfg.DataFiles.Length;i++)
            {
                string path=Path.GetFullPath(Path.Combine(game,"mods",cfg.DataFiles[i]));
                if(!expected.TryGetValue(cfg.DataFiles[i],out var pin)||pin!=cfg.DataShas[i]||!path.StartsWith(Path.Combine(game,"mods")+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase)||
                   !Confined(path)||Sha(path)!=cfg.DataShas[i])throw new InvalidDataException("data hash");
            }
            var args=Environment.GetCommandLineArgs();int at=Array.IndexOf(args,"--load");int cfgAt=Array.IndexOf(args,"--mods-cfg");
            if(args.Count(a=>a=="--mods-cfg")!=1||cfgAt<0||cfgAt+1>=args.Length||!Confined(args[cfgAt+1])||
               Path.GetDirectoryName(Path.GetFullPath(args[cfgAt+1]))!=run||
               !File.ReadAllLines(args[cfgAt+1]).SequenceEqual(new[]{"LEBWarehousePorter052QA.mod","LEBWarehousePorterStart052QA.mod","LEBWarehouseProductCold052QA.mod"},StringComparer.Ordinal))
                throw new InvalidDataException("wrong cold mod stack");
            if(args.Contains("--new-game")||args.Contains("--server")||!args.Contains("--no-gpu")||
               args.Count(a=>a=="--load")!=1||at<0||at+1>=args.Length||!Path.GetFullPath(args[at+1]).Equals(slot,StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("cold-only argv");
            ctx.AddSystem("leb-native-warehouse-product-cold052",_=>new Probe(ctx.Log,cfg,slot),SystemAnchor.End);
        }
        catch(Exception e)when(e is not OutOfMemoryException){ctx.Log("WAREHOUSE_COLD052 REFUSED "+e.GetType().Name);}
    }
    sealed class Probe(Action<string> log,Config cfg,string slot):ITickSystem,IWorldReady
    {
        readonly string generation=Guid.NewGuid().ToString("N").ToUpperInvariant();
        readonly string nonce=Guid.NewGuid().ToString("N").ToUpperInvariant();
        Disk? disk; bool enabled,done;long start;
        void Note(string code,object row)=>log("WAREHOUSE_COLD052 "+code+" "+JsonSerializer.Serialize(row,Json));
        void End(World w,string reason,bool pass,Witness? cold=null)
        {
            done=true;Note("END",new{w.Tick,pass,reason,generation,runtimeNonce=nonce,product=cold?.Product,units=cold?.Units,
                digest=cold?.Digest,x=cold?.X,y=cold?.Y,aliases=pass?0:-1,sourceCount=pass?0:-1,bagUnits=pass?0:-1,emptyBootstrap=false,transfers=0,saves=0});
        }
        public void Ready(World w,bool fromSave)
        {
            start=w.Tick;
            if(!fromSave||w.Start.SaveFolder is null||!Path.GetFullPath(w.Start.SaveFolder).Equals(slot,StringComparison.OrdinalIgnoreCase)||
               w.Settings.Server is not null||w.Players.Seats.Count!=1){End(w,"wrong-native-cold-start",false);return;}
            try{
                var saved=SaveGame.Load(slot);disk=ReadDisk(cfg.Warm.Site,saved.Zones.GetValueOrDefault(cfg.Warm.Site.Zone),cfg.TreeSeal);
                enabled=DiskMatches(cfg.Warm,disk);
                Note("DISK",new{w.Tick,exact=disk.Exact,nonempty=!disk.Empty,treeSeal=disk.TreeSeal,
                    digest=enabled?cfg.Warm.Digest:null,units=disk.Items.Sum(i=>i.Quantity),product=disk.Items.SingleOrDefault()?.BaseId,
                    x=disk.Items.SingleOrDefault()?.X,y=disk.Items.SingleOrDefault()?.Y});
                if(!enabled)End(w,"disk-variant-or-scope-refused",false);
            }catch(Exception e)when(e is not OutOfMemoryException){End(w,"disk:"+e.GetType().Name,false);}
        }
        bool ColdConserved(World w)
        {
            if(w.SystemOf<PopulationSystem>()?.Data is not {} p||
               p.Sites.Where(t=>t.InstanceId==cfg.Warm.Site.Town).Take(2).ToArray() is not [var town]||
               p.FactionOfSite(town.Index) is not (>=0 and var owner)||p.FactionId(owner)!=cfg.Warm.Site.Owner||
               town.Buildings.Where(b=>b.Key=="44.11:18205504-LEBWarehousePorter052QA-INGAME"&&b.BuildingId=="1863-gamedata.base").Take(2).ToArray() is not [var refinery]||
               ProductionSystem.TownWorkOf(w,refinery) is not {Output:{Count:0} output}||output.Recipe.Item!=cfg.Warm.Product||
               w.Squads.All.Where(s=>s.TemplateId=="18205506-LEBWarehousePorter052QA.mod"&&s.Faction==owner&&s.Town==town.Index).Take(2).ToArray() is not [var squad]||
               squad.Members.Take(2).ToArray() is not [var actor]||!w.Characters.TryResolveNext(actor,out var i)||
               w.Characters.Cold(i) is not {RecordId:"18205505-LEBWarehousePorter052QA.mod",IsPlayer:false,Medical:{Dead:false},Inventory:{} bag})return false;
            return !bag.All().Any(item=>item.Record==cfg.Warm.Product);
        }
        public void SlowWorld(World w)
        {
            if(done||!enabled)return;
            if(w.Tick-start>1800){End(w,"native-nonempty-grid-not-restored",false);return;}
            var r=Resolve(w,new Permit(cfg.Warm.Site,generation,true),cfg.Warm.Site.WorldLineage,generation);
            if(r.Bound is not {} binding)return;
            if(!ColdConserved(w)){End(w,"native-source-or-carry-custody-not-zero",false);return;}
            var cold=Observe(binding,cfg.Warm.Product,nonce,w.Tick);
            if(cold is null||disk is null||!ColdMatches(cfg.Warm,cold,disk,cfg.TreeSeal)){End(w,"native-grid-variant-or-count-refused",false);return;}
            End(w,"native-nonempty-cold-readonly",true,cold);
        }
    }
}
