#if MEITOU_DRY_QA
using Meitou.Data.Fcs;
using Meitou.Data.Gameplay.Construction;
using Meitou.Data.World;
using Meitou.Simulation.Items;
using Meitou.Simulation.Population;

namespace Meitou.Simulation.Production;

public sealed partial class ProductionSystem
{
    // Private-D research only. No package, loader hook, player command or world registration.
#if MEITOU_DRY_WAREHOUSE_QA
    internal const bool DryQaWarehouseFixture = true;
    internal const string DryQaTown = "18205500-LEBWarehousePorter052QA-INGAME";
    internal const string DryQaTownRecord = "18205501-LEBWarehousePorter052QA.mod";
    internal const string DryQaOwner = "18205502-LEBWarehousePorter052QA.mod";
    internal const string DryQaDonor = "44.11:18205503-LEBWarehousePorter052QA-INGAME";
    internal const string DryQaTarget = "44.11:18205504-LEBWarehousePorter052QA-INGAME";
    internal const string DryQaWorker = "18205510-LEBWarehousePorter052QA.mod";
    internal const string DryQaSquad = "18205511-LEBWarehousePorter052QA.mod";
    internal const string DryQaDepot = "44.11:18205514-LEBWarehousePorter052QA-INGAME";
#else
    internal const bool DryQaWarehouseFixture = false;
    internal const string DryQaDepot = "";
    internal const string DryQaTown = "18205330-LEBDryWorkshop052QA-INGAME";
    internal const string DryQaTownRecord = "18205331-LEBDryWorkshop052QA.mod";
    internal const string DryQaOwner = "18205332-LEBDryWorkshop052QA.mod";
    internal const string DryQaDonor = "44.11:18205333-LEBDryWorkshop052QA-INGAME";
    internal const string DryQaTarget = "44.11:18205334-LEBDryWorkshop052QA-INGAME";
    internal const string DryQaWorker = "18205335-LEBDryWorkshop052QA.mod";


    internal const string DryQaSquad = "18205336-LEBDryWorkshop052QA.mod";

#endif
    internal const string DryQaRaw = "1515-gamedata.base";
    internal const string DryQaMaterial = "1867-gamedata.base";

    internal enum DryUnitLeg { Take, Put }
    internal enum DryUnitReason { Committed, WrongPhase, Stale, NotQa, NotWorker, MissingSites, NoContact, WrongRecipe, NoRoom, WrongUnit }
    internal readonly record struct DryUnitCut(long Tick, long Version, int Source, int Bag, int Target);
    internal readonly record struct DryUnitReceipt(DryUnitReason Reason, DryUnitCut Before, DryUnitCut After, ItemInstance? Token);
    internal readonly record struct DryUnitAsk(DryUnitLeg Leg, CharacterId Worker, DryUnitCut Expected, ItemInstance? Token);

    private readonly record struct DryQaPending(World World, CharacterId Worker, ItemInstance Item, long PickupTick);
    private DryQaPending? _dryQaPending;

    // Not called by the stock engine. A future D runner needs its own real authorized role and
    // cargo planner, both of which remain deliberately absent here.
    internal DryUnitReceipt TryTransferUnit(World world, DryUnitAsk ask)
    {
        DryUnitReceipt Refuse(DryUnitReason why) => new(why, default, default, null);
        var chars = world.Characters;
        if (chars.Phase != TablePhase.Commit) return Refuse(DryUnitReason.WrongPhase);
        if (world.Tick != ask.Expected.Tick || world.Machines.Version != ask.Expected.Version)
            return Refuse(DryUnitReason.Stale);
        if (world.Settings.Server is not null || !string.IsNullOrEmpty(world.Start.SaveFolder) ||
            world.Players.Seats.Count != 1 || world.SystemOf<PopulationSystem>()?.Data is not { } population ||
            population.Sites.Where(t => t.InstanceId == DryQaTown).Take(2).ToArray() is not [var site] ||
            site.Town.Id != DryQaTownRecord)
            return Refuse(DryUnitReason.NotQa);
        int owner = population.FactionOfSite(site.Index);
        if (owner < 0 || owner == world.Player.Faction || population.FactionId(owner) != DryQaOwner)
            return Refuse(DryUnitReason.NotQa);
        if (!chars.IsAlive(ask.Worker) || !chars.TryResolveNext(ask.Worker, out int slot) ||
            chars.Cold(slot) is not { IsPlayer: false, RecordId: DryQaWorker, Age: >= .9f, SlaveState: 0, SlaveOwner: < 0,
                IsImprisoned: false, InCombat: false, Fleeing: false, Inventory: { } bag, Medical: { Dead: false, Incapacitated: false } } actor ||
            actor.Faction != owner || actor.NpcClass.ToString() != "Civilian" || actor.OrderQueue.Count != 0 ||
            actor.Guarding || !actor.Carrying.IsNone || !actor.CarriedBy.IsNone ||
            world.Squads.Find(actor.SquadId) is not { Shop: null, TemplateId: DryQaSquad } squad || squad.Town != site.Index ||
            squad.Faction != owner || squad.Ai?.Contract is not null || !squad.Members.Contains(ask.Worker) ||
            DryQaWarehouseFixture&&!DryQaCarryHost.WarehouseRole(world,ask.Worker,actor,false))
            return Refuse(DryUnitReason.NotWorker);
        if (site.Buildings.Where(b => b.Key == DryQaDonor).Take(2).ToArray() is not [var donor] ||
            site.Buildings.Where(b => b.Key == DryQaTarget).Take(2).ToArray() is not [var target] ||
            donor.IsShop || target.IsShop || world.Fixtures.IsDestroyed(donor) || world.Fixtures.IsDestroyed(target) ||
            population.LevelOwnerOf(donor, owner) != owner || population.LevelOwnerOf(target, owner) != owner ||
            TownWorkOf(world, donor) is not { } source || TownWorkOf(world, target) is not { } destination ||
            source.Site != TownWorkId(donor) || destination.Site != TownWorkId(target) ||
            !Live(world, source) || !Live(world, destination) ||
            !DryLoaded(world, source) || !DryLoaded(world, destination) || destination.Data.PowerOutput != 0)
            return Refuse(DryUnitReason.MissingSites);
        var contact = ask.Leg == DryUnitLeg.Take ? donor : target;
        if (world.SystemOf<Ai.AiSystem>() is null || !AtTownWork(world, slot, contact, 0) ||
            world.Walkability.InteriorNear(chars.Next[slot].Position, 4) is not null)
            return Refuse(DryUnitReason.NoContact);
        if ((ask.Leg == DryUnitLeg.Take && _dryQaPending is not null) ||
            (ask.Leg == DryUnitLeg.Put && (_dryQaPending is not { } pending || !ReferenceEquals(world, pending.World) ||
                ask.Worker != pending.Worker || !ReferenceEquals(ask.Token, pending.Item) || world.Tick <= pending.PickupTick)))
            return Refuse(DryUnitReason.WrongUnit);
        var canonical = new ItemFactory(_items.Db, _items.Constants).Create(DryQaRaw, 1);
        var result = CommitPreparedDryUnit(world.Machines, world.Tick, source, destination, bag, canonical, ask);
        if (result.Reason == DryUnitReason.Committed)
            _dryQaPending = result.Token is { } unit ? new(world, ask.Worker, unit, world.Tick) : null;
        return result;
    }

    // Isolated engine tests call this kernel on scratch objects. A World caller must pass the
    // checks above during its owned serial commit phase; do not expose this as a mod API.
    internal static DryUnitReceipt CommitPreparedDryUnit(MachineRegistry registry, long tick, Machine source,
        Machine target, Inventory bag, ItemInstance? canonical, DryUnitAsk ask)
    {
        DryUnitReceipt Refuse(DryUnitReason why) => new(why, default, default, null);
        if (ask.Leg is not (DryUnitLeg.Take or DryUnitLeg.Put) || source.Site != "townwork:" + DryQaDonor ||
            target.Site != "townwork:" + DryQaTarget || ReferenceEquals(source, target) ||
            source.Data is not { Function: MachineData.MineFunction, Farm: null, Id: "2073-gamedata.base" } ||
            target.Data is not { Function: MachineData.RefineryFunction, Farm: null, Id: "1863-gamedata.base" } ||
            source.Storage is not null || target.Storage is not null || target.Craft is not null ||
            source.Output is not { Recipe.Item: DryQaRaw } output ||
            target.Inputs is not [{ Item: DryQaRaw, Level: 0, StrayCount: 0 } input] ||
            output.Count < 0 || output.Count > output.Recipe.Capacity || input.Count < 0 ||
            source.Status is not (1 or 2) || !target.FillOrder.Contains(input) || target.Output is not { Full: false })
            return Refuse(DryUnitReason.WrongRecipe);
        if (bag.Backpack is not null || canonical is null || !DryPlain(canonical))
            return Refuse(DryUnitReason.WrongUnit);
        int index = bag.Items.FindIndex(i => i.Record == DryQaRaw);
        int bagUnits = index < 0 ? 0 : bag.Items[index].Quantity;
        var before = new DryUnitCut(tick, registry.Version, output.Count, bagUnits, input.Count);
        if (before != ask.Expected || registry.Version == long.MaxValue)
            return Refuse(DryUnitReason.Stale);
        if (input.FillRoom < 1) return Refuse(DryUnitReason.NoRoom);

        if (ask.Leg == DryUnitLeg.Take)
        {
            if (ask.Token is not null || index >= 0 || output.Count < 1) return Refuse(DryUnitReason.WrongUnit);
            if (!bag.FindCell("main", canonical.Width, canonical.Height, out int x, out int y) || bag.Items.Count == int.MaxValue)
                return Refuse(DryUnitReason.NoRoom);
            // Do all allocation and item setup before touching a live item or count.
            canonical.Section = "main";
            canonical.X = x;
            canonical.Y = y;
            var receipt = new DryUnitReceipt(DryUnitReason.Committed, before,
                before with { Version = before.Version + 1, Source = before.Source - 1, Bag = 1 }, canonical);
            bag.Items.EnsureCapacity(bag.Items.Count + 1);
            // These operations neither allocate nor call into observers; commit phase is not parallel.
            bag.Items.Add(canonical);
            output.Count--;
            if (source.Status == 1) source.Status = 2;
            registry.Touch();
            return receipt;
        }
        if (index < 0 || bagUnits != 1 || ask.Token is not { Section: "main" } token ||
            !ReferenceEquals(token, bag.Items[index]) || bag.Items.Count(i => i.Record == DryQaRaw) != 1 ||
            !DryPlain(token) || token.Width != canonical.Width || token.Height != canonical.Height || token.Quality != canonical.Quality || token.Level != canonical.Level || token.ColourId != canonical.ColourId)
            return Refuse(DryUnitReason.WrongUnit);
        var deposited = new DryUnitReceipt(DryUnitReason.Committed, before,
            before with { Version = before.Version + 1, Bag = 0, Target = before.Target + 1 }, null);
        bag.Items.RemoveAt(index); // checked exact token while in the same exclusive serial phase
        input.Count++;
        registry.Touch();
        return deposited;
    }

    private static bool DryLoaded(World world, Machine m)
    {
        var zone = WorldLayout.ZoneOf(m.Position.X, m.Position.Z);
        return world.ActiveZones?.Contains(zone) == true && world.LoadedZones?.Contains(zone) == true &&
            !world.Walkability.AwaitsMesh(m.Position.X, m.Position.Z);
    }

    private static bool DryPlain(ItemInstance unit) =>
        unit is { Record: DryQaRaw, Type: FcsRecordType.Item, Quantity: 1, Death: false, Unique: false, IsLocked: false,
            Lock: null, IsFood: false, ItemFunction: 0, Contents: null, Buyback: null, Width: 6, Height: 4, Rotated: false } &&
        unit.Mark == StolenMark.None && unit.MaterialId == DryQaMaterial && unit.CompanyId == "" && unit.Tags == "" &&
        float.IsFinite(unit.Quality) && unit.Charges == unit.MaxCharges && unit.MaxCharges is 0 or 1;
    // Detached accounting: no caller in World/host and no ability to mutate a native object.
    // Certificates here must come from an independent exact-fixture native observer in a future integration.
    internal sealed class DryTwoLotLedger(World world,CharacterId carrier)
    {
        internal enum Stage { AwaitVirgin, AwaitMined, Certified, Held, AwaitWork, ObservedOutput, Refused }
        internal Stage Current { get; private set; }
        internal int Delivered { get; private set; }
        private long _emptyTick=-1,_minedTick=-1,_pickupTick=-1,_lastPut=-1,_workTick=-1;
        private ItemInstance? _held,_previous;
        private CharacterId _operator=CharacterId.None;
        private float _lastProgress;
        private bool _sawConsumption;

        private bool Fail(){Current=Stage.Refused;return false;}
        private bool Exact(World live,CharacterId actor)=>ReferenceEquals(world,live)&&!carrier.IsNone&&actor==carrier;
        internal bool Quarry(World live,CharacterId actor,long tick,int stock,int bag,int target,float level,float progress,
            int output,bool targetIdle,bool nativeQuarryOperator)
        {
            if(Current is not (Stage.AwaitVirgin or Stage.AwaitMined))return false;
            if(!Exact(live,actor)||tick<=_lastPut||bag!=0||target!=Delivered||level!=0||progress!=0||output!=0||!targetIdle)
                return Fail();
            if(stock==0){_emptyTick=tick;Current=Stage.AwaitMined;return true;}
            if(stock!=1||Current!=Stage.AwaitMined||tick!=_emptyTick+1||!nativeQuarryOperator)return Fail();
            _minedTick=tick;Current=Stage.Certified;return true;
        }

        internal bool Receipt(World live,CharacterId actor,DryUnitLeg leg,long tick,long version,DryUnitReceipt receipt,
            ItemInstance token,bool ownedNativeWalkArrival)
        {
            if(Current is Stage.Refused or Stage.AwaitWork or Stage.ObservedOutput)return false;
            var (reason,before,after,returned)=receipt;
            if(!Exact(live,actor)||reason!=DryUnitReason.Committed||before.Tick!=tick||after.Tick!=tick||
               before.Version<0||before.Version==long.MaxValue||after.Version!=before.Version+1||after.Version!=version)return Fail();
            if(leg==DryUnitLeg.Take)
            {
                if(Current!=Stage.Certified||tick<_minedTick||tick-_minedTick>300||!ReferenceEquals(token,returned)||
                   ReferenceEquals(token,_previous)||before.Source!=1||after.Source!=0||before.Bag!=0||after.Bag!=1||
                   before.Target!=Delivered||after.Target!=Delivered)return Fail();
                _held=token;_pickupTick=tick;Current=Stage.Held;return true;
            }
            if(Current!=Stage.Held||!ownedNativeWalkArrival||tick<=_pickupTick||tick-_pickupTick>18000||
               !ReferenceEquals(_held,token)||returned is not null||before.Bag!=1||after.Bag!=0||
               before.Source!=0||after.Source!=0||before.Target!=Delivered||after.Target!=Delivered+1)return Fail();
            Delivered++;_lastPut=tick;_previous=_held;_held=null;_emptyTick=-1;
            Current=Delivered==2?Stage.AwaitWork:Stage.AwaitVirgin;
            return true;
        }

        // Raw availability is the native Count + Level, not Count alone. The stock output awards at 0.999f.
        internal bool Work(World live,CharacterId worker,long tick,int input,float level,float progress,int output,
            bool exactNativeOperator)
        {
            if(Current!=Stage.AwaitWork)return false;
            if(!ReferenceEquals(world,live)||worker.IsNone||!exactNativeOperator||tick<=_lastPut||tick<=_workTick||
               tick-_lastPut>18000||input<0||input>2||!float.IsFinite(level)||level<0||level>1||
               !float.IsFinite(progress)||progress<0||progress>1||output is <0 or >1||
               !_operator.IsNone&&_operator!=worker)return Fail();
            float left=input+level,spent=2-left;
            if(output==0)
            {
                if(MathF.Abs(spent-2*progress)>.0005f||progress<_lastProgress||progress>=.999f)return Fail();
                _sawConsumption|=spent>.0005f;
                _lastProgress=progress;
            }
            else
            {
                if(!_sawConsumption||_workTick+1!=tick||left>.0025f||input!=0||progress>.001f)return Fail();
                Current=Stage.ObservedOutput;
            }
            _operator=worker;_workTick=tick;
            return true;
        }
    }
    // Generic detached dry-material path. No World host calls this; the reviewed future host
    // must independently derive the two exact native owner/role/contact certificates.
    internal sealed record NativeLotScope(World World,string Town,int Owner,string Source,string Target,
        CharacterId Producer,string ProducerPackage,CharacterId Porter,string PorterPackage);
    internal readonly record struct NativeLotCut(long Tick,long Version,int Stock,int Bag,int Target,float Level);
    internal readonly record struct NativeLotReceipt(bool Committed,NativeLotCut Before,NativeLotCut After,ItemInstance? Unit);
    internal sealed class PreparedNativeConsumerLot
    {
        private readonly NativeLotScope _scope;
        private readonly Machine _source,_target;
        private readonly InputSlot _input;
        private readonly Inventory _bag;
        private readonly string _record;
        private long _emptyTick=-1,_minedTick=-1,_pickupTick=-1;
        private ItemInstance? _unit;
        private WarehouseReceiptLedger.Variant? _variant;
        private bool _certified,_terminal;
        private PreparedNativeConsumerLot(NativeLotScope scope,Machine source,Machine target,Inventory bag,string record,InputSlot input)
        { _scope=scope;_source=source;_target=target;_bag=bag;_record=record;_input=input; }
        internal string Record=>_record;

        internal static PreparedNativeConsumerLot? Prepare(NativeLotScope scope,Machine source,Machine target,Inventory bag,
            bool independentlyVerifiedOwnerAndRoles)
        {
            if(!independentlyVerifiedOwnerAndRoles||scope.World.Characters.Phase!=TablePhase.Commit||scope.Owner<0||
               scope.Producer.IsNone||scope.Porter.IsNone||scope.Producer==scope.Porter||
               string.IsNullOrWhiteSpace(scope.ProducerPackage)||string.IsNullOrWhiteSpace(scope.PorterPackage)||
               string.IsNullOrWhiteSpace(scope.Town)||scope.Source!=source.Site||scope.Target!=target.Site||scope.Source==scope.Target||
               !IsTownWork(scope.Source)||!IsTownWork(scope.Target)||ReferenceEquals(source,target)||source.Farm is not null||
               target.Farm is not null||source.Storage is not null||target.Storage is not null||source.Craft is not null||target.Craft is not null||
               source.Output is not { Count:0,Recipe.Item:{Length:>0} record }||
               target.Output is not { Full:false }||target.Output.Recipe.Item==record||
               target.Inputs.Where(x=>x.Item==record).Take(2).ToArray() is not [var matched]||
               !EligibleSlot(target,matched)||bag.Backpack is not null||bag.All().Any(x=>x.Record==record)||
               !ReferenceEquals(scope.World.Machines.Find(source.Site),source)||!ReferenceEquals(scope.World.Machines.Find(target.Site),target))return null;
            return new(scope,source,target,bag,record,matched);
        }

        // Initial dry whole-unit lane deliberately excludes crops, partial native Level,
        // strays and duplicate SKU inputs. Recipe rate is not interpreted as transferred count.
        private static bool EligibleSlot(Machine target,InputSlot slot)=>
            float.IsFinite(slot.Rate)&&slot.Rate>0&&slot.Count>=0&&slot.Count<slot.Recipe.Capacity&&
            slot.Level==0&&slot.StrayCount==0&&slot.FillRoom>0&&target.FillOrder.Contains(slot);

        private bool Exact(NativeLotScope context)=>!_terminal&&context==_scope&&context.World.Characters.Phase==TablePhase.Commit&&
            ReferenceEquals(context.World.Machines.Find(_source.Site),_source)&&ReferenceEquals(context.World.Machines.Find(_target.Site),_target)&&
            _source.Output is { } o&&o.Recipe.Item==_record&&o.Count>=0&&o.Count<=o.Recipe.Capacity&&
            _target.Output is {Full:false}&&_target.Inputs.Where(x=>x.Item==_record).Take(2).ToArray() is [var input]&&
            ReferenceEquals(input,_input)&&EligibleSlot(_target,_input)&&_bag.Backpack is null;
        private NativeLotCut Cut(NativeLotScope s)=>new(s.World.Tick,s.World.Machines.Version,_source.Output!.Count,
            _bag.All().Where(x=>x.Record==_record).Sum(x=>x.Quantity),_input.Count,_input.Level);
        private bool Refuse(){_terminal=true;return false;}
        private NativeLotReceipt Stop(){_terminal=true;return new(false,default,default,null);}
        internal bool ObserveProduced(NativeLotScope context,CharacterId exactProducer,bool nativeOperationAndContact)
        {
            if(!Exact(context)||exactProducer!=context.Producer||_certified||Cut(context).Bag!=0)return Refuse();
            var cut=Cut(context);
            if(cut.Stock==0){_emptyTick=cut.Tick;return true;}
            if(cut.Stock!=1||_emptyTick<0||cut.Tick!=_emptyTick+1||!nativeOperationAndContact)return Refuse();
            _minedTick=cut.Tick;_certified=true;return true;
        }

        private bool Plain(ItemInstance i)=>i.Record==_record&&i is
            { Type:FcsRecordType.Item,Quantity:1,Death:false,Unique:false,IsLocked:false,Lock:null,IsFood:false,
                ItemFunction:0,Contents:null,Buyback:null,Rotated:false }&&i.Mark==StolenMark.None&&
            i.Width>0&&i.Height>0&&float.IsFinite(i.Quality)&&i.Charges==i.MaxCharges&&i.MaxCharges is 0 or 1;

        internal NativeLotReceipt Take(NativeLotScope context,CharacterId exactPorter,NativeLotCut expected,ItemFactory factory,
            bool actualOwnedGoalAndSourceContact)
        {
            if(!Exact(context)||exactPorter!=context.Porter||!actualOwnedGoalAndSourceContact||!_certified||_unit is not null||
               expected!=Cut(context)||expected.Tick<_minedTick||expected.Tick-_minedTick>300||expected.Stock!=1||expected.Bag!=0||
               expected.Version<0||expected.Version==long.MaxValue||factory.Create(_record,1) is not {} canonical||!Plain(canonical)||
               ! _bag.FindCell("main",canonical.Width,canonical.Height,out int x,out int y)||_bag.Items.Count==int.MaxValue)
                return Stop();
            _bag.Items.EnsureCapacity(_bag.Items.Count+1);
            canonical.Section="main";canonical.X=x;canonical.Y=y;
            var variant=WarehouseReceiptLedger.Of(canonical);
            var receipt=new NativeLotReceipt(true,expected,expected with{Version=expected.Version+1,Stock=0,Bag=1},canonical);
            _bag.Items.Add(canonical);_source.Output!.Count--;if(_source.Status==1)_source.Status=2;context.World.Machines.Touch();
            _unit=canonical;_variant=variant;_pickupTick=expected.Tick;
            return receipt;
        }

        internal NativeLotReceipt Put(NativeLotScope context,CharacterId exactPorter,NativeLotCut expected,ItemInstance token,
            bool actualOwnedGoalAndTargetContact,bool witnessedNativeWalk)
        {
            if(!Exact(context)||exactPorter!=context.Porter||!actualOwnedGoalAndTargetContact||!witnessedNativeWalk||
               !_certified||!ReferenceEquals(_unit,token)||!Plain(token)||_variant!=WarehouseReceiptLedger.Of(token)||
               expected!=Cut(context)||expected.Stock!=0||expected.Bag!=1||expected.Level!=0||expected.Tick<=_pickupTick||
               expected.Tick-_pickupTick>900||expected.Version<0||expected.Version==long.MaxValue||
               token.Section!="main"||_bag.Items.Count(x=>ReferenceEquals(x,token))!=1||_bag.All().Count(x=>x.Record==_record)!=1)
                return Stop();
            int index=_bag.Items.IndexOf(token);
            if(index<0||_input.Count==int.MaxValue)return Stop();
            var receipt=new NativeLotReceipt(true,expected,expected with{Version=expected.Version+1,Bag=0,Target=expected.Target+1},null);
            _bag.Items.RemoveAt(index);_input.Count++;context.World.Machines.Touch();
            _terminal=true;_unit=null;
            return receipt;
        }
    }
    // Detached serial kernel, deliberately not wired to the World or loaded actor. Native callers
    // must independently bind the actual container alias/permissions and production/held-goal proof.
    internal readonly record struct WarehouseCut(long Tick,long Version,int Stock,int Bag,int Grid);
    internal readonly record struct WarehouseMove(bool Committed,WarehouseCut Before,WarehouseCut After,ItemInstance? Item);
    internal sealed class PreparedWarehouseLot(Machine source,Inventory bag,Inventory grid,string record)
    {
        private ItemInstance? _item;
        private WarehouseReceiptLedger.Variant? _variant;
        private long _pickupTick=-1;
        private bool _delivered;
        private static WarehouseMove Refused=>new(false,default,default,null);
        private WarehouseCut Cut(MachineRegistry registry,long tick)=>
            new(tick,registry.Version,source.Output?.Count??-1,bag.All().Where(i=>i.Record==record).Sum(i=>i.Quantity),
                grid.All().Where(i=>i.Record==record).Sum(i=>i.Quantity));
        private bool PlainUnit(ItemInstance i)=>i.Record==record&&i is
            { Type:FcsRecordType.Item,Quantity:1,Death:false,Unique:false,IsLocked:false,Lock:null,IsFood:false,
                ItemFunction:0,Contents:null,Buyback:null,Rotated:false }&&i.Mark==StolenMark.None&&
            i.Width>0&&i.Height>0&&float.IsFinite(i.Quality)&&i.Charges==i.MaxCharges&&i.MaxCharges is 0 or 1;
        private bool Exact(MachineRegistry registry,long tick,WarehouseCut expected)=>
            tick>=0&&registry.Version>=0&&registry.Version<long.MaxValue&&!_delivered&&
            !ReferenceEquals(bag,grid)&&bag.Backpack is null&&grid.Backpack is null&&
            source.Output is { } output&&output.Recipe.Item==record&&output.Count>=0&&output.Count<=output.Recipe.Capacity&&
            !string.IsNullOrWhiteSpace(record)&&ReferenceEquals(registry.Find(source.Site),source)&&
            Cut(registry,tick)==expected;

        internal WarehouseMove TakePrepared(MachineRegistry registry,long tick,WarehouseCut expected,ItemInstance canonical)
        {
            if(!Exact(registry,tick,expected)||_item is not null||expected.Stock!=1||expected.Bag!=0||expected.Grid!=0||
               grid.Items.Count!=0||!PlainUnit(canonical)||bag.All().Any(i=>ReferenceEquals(i,canonical)||i.Record==record)||
               !grid.FindCell("main",canonical.Width,canonical.Height,out _,out _)||
               !bag.FindCell("main",canonical.Width,canonical.Height,out int x,out int y)||bag.Items.Count==int.MaxValue)
                return Refused;
            // Allocate any List backing capacity before removing material from the actual output.
            bag.Items.EnsureCapacity(bag.Items.Count+1);
            canonical.Section="main";canonical.X=x;canonical.Y=y;
            var variant=WarehouseReceiptLedger.Of(canonical);
            var receipt=new WarehouseMove(true,expected,expected with{Version=expected.Version+1,Stock=0,Bag=1},canonical);
            // No callbacks, allocations, inventory merging or fallible validation after this cut.
            bag.Items.Add(canonical);source.Output!.Count--;if(source.Status==1)source.Status=2;registry.Touch();
            _item=canonical;_variant=variant;_pickupTick=tick;
            return receipt;
        }

        internal WarehouseMove PutPrepared(MachineRegistry registry,long tick,WarehouseCut expected,ItemInstance token)
        {
            if(!Exact(registry,tick,expected)||tick<=_pickupTick||tick-_pickupTick>900||
               expected.Stock!=0||expected.Bag!=1||expected.Grid!=0||grid.Items.Count!=0||
               !ReferenceEquals(token,_item)||!PlainUnit(token)||_variant!=WarehouseReceiptLedger.Of(token)||
               token.Section!="main"||bag.Items.Count(i=>ReferenceEquals(i,token))!=1||
               bag.All().Count(i=>i.Record==record)!=1||
               !grid.FindCell("main",token.Width,token.Height,out int x,out int y)||grid.Items.Count==int.MaxValue)
                return Refused;
            int index=bag.Items.IndexOf(token);
            if(index<0||!grid.IsFree("main",x,y,token.Width,token.Height))return Refused;
            // Native fixed-cell MoveIntoGrid shape, but exact top-level index and preallocated
            // destination guarantee a non-failing finite sequence with no other actor observing it.
            grid.Items.EnsureCapacity(grid.Items.Count+1);
            var receipt=new WarehouseMove(true,expected,expected with{Version=expected.Version+1,Bag=0,Grid=1},token);
            bag.Items.RemoveAt(index);token.Section="main";token.X=x;token.Y=y;grid.Items.Add(token);registry.Touch();
            _delivered=true;_item=null;
            return receipt;
        }
    }
    // Generic detached acceptance ledger for one independently produced native item.
    // It never invokes a game command or writes a native Inventory or ItemInstance.
    internal sealed class WarehouseReceiptLedger(World world,string town,int owner,string source,string target,string record)
    {
        internal readonly record struct Variant(string Record,string Material,string Company,int Level,float Quality,float Charges,
            float MaxCharges,int Width,int Height,StolenMark Mark);
        internal sealed record Entry(ItemInstance Item,Variant Variant,int Quantity,string Section,int X,int Y,bool Rotated);
        internal sealed record Cut(long Tick,long Version,int Stock,Inventory Bag,Inventory Grid,Entry[] Carried,Entry[] Stored);
        internal enum Stage { Virgin, Produced, Held, Delivered, Refused }
        internal Stage Current {get;private set;}
        private Cut? _virgin,_produced,_picked;
        private CharacterId _carrier=CharacterId.None;
        private ItemInstance? _unit;
        internal static Variant Of(ItemInstance i)=>new(i.Record,i.MaterialId,i.CompanyId,i.Level,i.Quality,i.Charges,
            i.MaxCharges,i.Width,i.Height,i.Mark);
        internal static Entry Copy(ItemInstance i)=>new(i,Of(i),i.Quantity,i.Section,i.X,i.Y,i.Rotated);
        internal static Cut Observe(long tick,long version,int stock,Inventory bag,Inventory grid)=>
            new(tick,version,stock,bag,grid,bag.All().Select(Copy).ToArray(),grid.All().Select(Copy).ToArray());
        private bool Scoped(World w,string t,int f,string a,string b,string sku,bool exactNativeScope)=>
            exactNativeScope&&ReferenceEquals(world,w)&&owner>=0&&f==owner&&town==t&&source==a&&target==b&&record==sku&&
            !string.IsNullOrWhiteSpace(town)&&!string.IsNullOrWhiteSpace(source)&&!string.IsNullOrWhiteSpace(target)&&
            source!=target&&!string.IsNullOrWhiteSpace(record);
        private bool Refuse(){Current=Stage.Refused;return false;}
        private static bool Same(Cut a,Cut b)=>ReferenceEquals(a.Bag,b.Bag)&&ReferenceEquals(a.Grid,b.Grid)&&
            !ReferenceEquals(a.Bag,a.Grid);
        private static bool EqualExcept(Entry[] a,Entry[] b,ItemInstance? exclude=null)
        {
            var aa=a.Where(x=>!ReferenceEquals(x.Item,exclude)).ToArray();
            var bb=b.Where(x=>!ReferenceEquals(x.Item,exclude)).ToArray();
            return aa.Length==bb.Length&&aa.Distinct().Count()==aa.Length&&bb.Distinct().Count()==bb.Length&&
                aa.ToHashSet().SetEquals(bb);
        }
        private bool Plain(ItemInstance i)=>i.Record==record&&i is
            { Type:FcsRecordType.Item,Quantity:1,Death:false,Unique:false,IsLocked:false,Lock:null,IsFood:false,
                ItemFunction:0,Contents:null,Buyback:null,Rotated:false }&&i.Mark==StolenMark.None&&
            i.Width>0&&i.Height>0&&float.IsFinite(i.Quality)&&i.Charges==i.MaxCharges&&i.MaxCharges is 0 or 1;
        private static bool NativeEdge(Cut a,Cut b)=>Same(a,b)&&a.Tick==b.Tick&&a.Version>=0&&a.Version<long.MaxValue&&
            b.Version==a.Version+1;
        private bool NoSku(Entry[] e)=>e.All(x=>x.Variant.Record!=record);

        internal bool Produced(World w,string t,int f,string a,string b,string sku,CharacterId carrier,Cut observed,
            bool exactNativeScope,bool independentNativeProduction)
        {
            if(Current!=Stage.Virgin)return false;
            if(!Scoped(w,t,f,a,b,sku,exactNativeScope)||carrier.IsNone||!NoSku(observed.Carried)||observed.Stored.Length!=0||
               ReferenceEquals(observed.Bag,observed.Grid)||observed.Version<0)return Refuse();
            if(observed.Stock==0)
            {
                if(_virgin is not null&&(carrier!=_carrier||!Same(_virgin,observed)||observed.Tick<=_virgin.Tick))
                    return Refuse();
                _carrier=carrier;_virgin=observed;return true;
            }
            if(observed.Stock!=1||_virgin is not {} prior||carrier!=_carrier||!Same(prior,observed)||
               observed.Tick!=prior.Tick+1||!independentNativeProduction)return Refuse();
            _produced=observed;Current=Stage.Produced;return true;
        }

        internal bool Pickup(World w,string t,int f,string a,string b,string sku,CharacterId carrier,Cut before,Cut after,
            ItemInstance token,Variant canonical,bool exactNativeScope,bool sourceContact)
        {
            if(Current!=Stage.Produced)return false;
            if(!Scoped(w,t,f,a,b,sku,exactNativeScope)||!sourceContact||carrier!=_carrier||_produced is not {} made||
               !Same(made,before)||before.Tick<made.Tick||before.Tick-made.Tick>300||before.Version<made.Version||
               !NativeEdge(before,after)||before.Stock!=1||after.Stock!=0||before.Stored.Length!=0||after.Stored.Length!=0||
               !NoSku(before.Carried)||after.Carried.Where(x=>x.Variant.Record==record).ToArray() is not [var held]||
               !ReferenceEquals(held.Item,token)||!Plain(token)||held.Variant!=canonical||held.Section!="main"||
               !EqualExcept(before.Carried,after.Carried,token))return Refuse();
            _unit=token;_picked=after;Current=Stage.Held;return true;
        }

        internal bool Put(World w,string t,int f,string a,string b,string sku,CharacterId carrier,Cut before,Cut after,
            ItemInstance token,bool exactNativeScope,bool storageContact,bool witnessedOwnedWalk)
        {
            if(Current!=Stage.Held)return false;
            if(!Scoped(w,t,f,a,b,sku,exactNativeScope)||!storageContact||!witnessedOwnedWalk||carrier!=_carrier||
               !ReferenceEquals(token,_unit)||_picked is not {} pickup||!Same(pickup,before)||before.Tick<=pickup.Tick||
               before.Tick-pickup.Tick>900||before.Version<pickup.Version||!NativeEdge(before,after)||before.Stock!=0||after.Stock!=0||
               before.Stored.Length!=0||after.Stored is not [var stored]||!ReferenceEquals(stored.Item,token)||!Plain(token)||
               before.Carried.Where(x=>x.Variant.Record==record).ToArray() is not [var carried]||
               !ReferenceEquals(carried.Item,token)||carried.Variant!=stored.Variant||
               pickup.Carried.Single(x=>ReferenceEquals(x.Item,token)).Variant!=stored.Variant||
               stored.Section!="main"||!NoSku(after.Carried)||!EqualExcept(before.Carried,after.Carried,token))return Refuse();
            Current=Stage.Delivered;return true;
        }
    }
}
#endif
