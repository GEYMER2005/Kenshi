using System.Numerics;
using Meitou.Data;
using Meitou.Data.Fcs;
using Meitou.Data.World;
using Meitou.Simulation;
using Meitou.Simulation.Ai;
using Meitou.Simulation.Factions;
using Meitou.Simulation.Items;
using Meitou.Simulation.Movement;
using Meitou.Simulation.Population;
using Meitou.Simulation.Trading;
using A=LivingEconomyBridge.Meitou.NativePaidFlowAudit052;

// Standalone native Windows DLL harness. Never opens a game or save, runs no AI
// chooser/real player. The direct stock NpcTrade.Buy is the only transaction writer.
// This harness supplies the due scheduling metadata before and after the call.
internal static class NativePurchaseCanary
{
    static FcsRecord Record(string id,FcsRecordType type,Action<FcsRecord>? fill=null)
    {
        var r=new FcsRecord{StringId=id,Flags=0x10,Name=id,RecordType=type};fill?.Invoke(r);return r;
    }
    sealed class Observer:ITradeObserver
    {
        internal int Calls;
        internal Action<World,TradeSale>? OnSale;
        public void Traded(World w,in TradeSale sale){Calls++;OnSale?.Invoke(w,sale);}
    }
    internal static void Run(Action<bool,string> check)
    {
        Case(false,3,true,false,false,check);
        Case(true,3,false,false,false,check);
        Case(false,1,false,false,false,check);
        Case(true,1,false,false,false,check);
        Case(true,3,false,true,false,check);
        Case(true,3,false,false,true,check);
        Case(false,0,false,false,false,check);
    }
    static void Case(bool kept,int stock,bool extra,bool poor,bool full,Action<bool,string> check)
    {
        const string townId="native-paid-town",ownerId="native-paid-owner",townInstance="native-paid-town-instance";
        const string itemId="native-paid-item",boxId="native-paid-box",homeId="native-paid-home",gridId="native-paid-grid";
        var file=new FcsFile();file.Records.AddRange([
            Record("204-gamedata.base",FcsRecordType.Faction),Record(ownerId,FcsRecordType.Faction),
            Record(townId,FcsRecordType.Town,r=>{r.Ints["type"]=2;r.References["faction"]=[new(ownerId,0,0,0)];}),
            Record(itemId,FcsRecordType.Item,r=>{r.Ints["value"]=60;r.Ints["item function"]=3;r.Ints["stackable"]=10;r.Ints["inventory width"]=1;r.Ints["inventory height"]=1;r.Floats["charges"]=1;}),
            Record(boxId,FcsRecordType.Building),Record(homeId,FcsRecordType.Building)]);
        var db=new GameDatabase();db.Apply(file,"native-paid-only.mod");
        var fixture=new TownFixture(gridId,boxId,false,Vector3.Zero,0){Function=TownBuildings.ShopFunction,StorageWidth=5,StorageHeight=5};
        var building=new TownBuilding(homeId,homeId,"QA private home",Vector3.Zero,0,true,false,[]){Fixtures=[fixture]};
        var data=PopulationData.Create(db,[new TownPlacement(townInstance,townId,Vector3.Zero,null)],
            buildings:new Dictionary<string,List<TownBuilding>>{{townInstance,[building]}});
        int owner=data.FactionIndex(ownerId);
        if(owner<0||owner==data.PlayerFaction)throw new Exception("synthetic owner mismatch");
        var observer=new Observer();var audit=new A();
        using var w=new World(new WorldSettings{Seed=7,StartHours=12,PublishSnapshots=false},new OpenGroundWalkability((_,_)=>0),[observer]);
        w.Player.Faction=data.PlayerFaction;w.Player.Money=750;
        var seller=new Squad{Id=1,TemplateId="native-private-seller",Faction=owner,Town=0,HomeBuilding=building};seller.Money=1000;w.Squads.Add(seller);
        var buyer=new Squad{Id=2,TemplateId="native-private-buyer",Faction=owner,Town=0};buyer.Money=poor?0:1000;w.Squads.Add(buyer);
        var bag=new Inventory(full?1:6,full?1:6);var mind=new AiMind{Squad=buyer,NextBuyTick=w.Tick+1};
        var cold=new CharacterCold{Faction=owner,SquadId=buyer.Id,IsPlayer=false,Inventory=bag,Ai=mind};
        var pos=new Vector3(100,0,100);var actor=w.Characters.Spawn(new CharacterHot{Alive=true,Health=100,Position=pos,Task=(byte)CharacterTask.Idle},cold,w.Tick);
        buyer.Members.Add(actor);buyer.Leader=actor;
        w.Fixtures.RegisterSite(w,data,0);
        var shelf=w.Fixtures.Find(gridId)?.Contents??throw new Exception("native fixture not registered");
        var product=data.Items.Create(itemId,Math.Max(1,stock))??throw new Exception("native item missing");
        product.Section="main";product.X=0;product.Y=0;
        if(stock>0)shelf.Items.Add(product);
        if(extra){var another=data.Items.Create(itemId,2)!;another.Section="main";another.X=1;another.Y=0;shelf.Items.Add(another);}
        ItemInstance? blocked=null;
        if(full){blocked=new ItemInstance{Record="native-private-blocker",Type=FcsRecordType.Item,Name="blocked",Quantity=1,Width=1,Height=1,Section="main"};bag.Items.Add(blocked);}
        var beforeObjects=shelf.Items.ToArray();int beforeQty=beforeObjects.Sum(i=>i.Quantity);long buyerMoney=buyer.Money,sellerMoney=seller.Money;
        var binding=new A.Binding(townInstance,homeId,gridId,owner,buyer.Id,seller.Id,actor,buyer.Members.ToArray(),w,building,buyer,seller,bag,
            new Dictionary<string,Inventory>{{gridId,shelf}});
        A.Cut Capture()=>A.Capture(w.Tick,12,binding,w.Characters.Next[actor.Slot].Position,mind.NextBuyTick,buyer.Money,seller.Money,w.Player.Money)??throw new Exception("native cut");
        if(!audit.Begin(w.Tick,[Capture()]))throw new Exception("native candidate open");
        A.Cut? callback=null;TradeSale sale=default;
        observer.OnSale=(world,actual)=>{if(!ReferenceEquals(world,w))throw new Exception("foreign world");sale=actual;audit.Callback(actual);callback=Capture();};
        long due=mind.NextBuyTick;w.RunTicks(1);if(w.Tick!=due)throw new Exception("due native tick mismatch");
        ulong roll=Enumerable.Range(0,1000).Select(i=>(ulong)i).First(r=>(Rng.Float(Rng.Mix(r))<=NpcTrade.KeepChance)==kept);
        var market=new Market(data,w.Seed);
        var outcome=NpcTrade.Buy(w,market,data.PlayerFaction,actor.Slot,building,data.Items.Info(itemId)!.Function,roll);
        // BuyForShoppers adjusts the next due tick after the sale function returns.
        mind.NextBuyTick=w.Tick+120;
        var receipts=audit.Close(w.Tick,callback is {} mid?[(mid,Capture())]:[]);
        string name=$"actual NpcTrade.Buy kept={kept} stock={stock} extra={extra} poor={poor} full={full}";
        Console.WriteLine($"NATIVE_BUY_DIAG {name}: result={outcome} calls={observer.Calls} captured={callback is not null} delivered={sale.Delivered} price={sale.Price} buyer={buyerMoney}->{buyer.Money} seller={sellerMoney}->{seller.Money} player={w.Player.Money} shelf={beforeQty}->{shelf.Items.Sum(i=>i.Quantity)} bag={bag.Items.Sum(i=>i.Quantity)} receipts={receipts.Count} owner={owner} playerFaction={data.PlayerFaction} productFunc={data.Items.Info(itemId)?.Function} productCharges={product.Charges} max={product.MaxCharges} tick={w.Tick}");
        if(poor||full||stock==0)
        {
            check(outcome==(stock==0?NpcSale.NoItem:NpcSale.Failed)&&observer.Calls==0&&receipts.Count==0&&buyer.Money==buyerMoney&&seller.Money==sellerMoney&&w.Player.Money==750&&
                shelf.Items.SequenceEqual(beforeObjects)&&shelf.Items.Sum(i=>i.Quantity)==beforeQty&&(blocked is null?bag.Items.Count==0:bag.Items.Count==1&&ReferenceEquals(blocked,bag.Items[0])),name+" denied with unchanged cash/custody and no native callback");
            return;
        }
        check(outcome==NpcSale.Sold&&observer.Calls==1&&callback is not null&&sale.Delivered==kept&&sale.Price>0&&seller.Money-sellerMoney==sale.Price&&buyerMoney-buyer.Money==sale.Price&&
            w.Player.Money==750&&shelf.Items.Sum(i=>i.Quantity)==beforeQty-1&&shelf.Items.All(i=>beforeObjects.Any(old=>ReferenceEquals(old,i))),name+" native physical shelf debit and cash reconciliation");
        check(kept?bag.Items.Count==1&&bag.Items[0].Quantity==1&&bag.Items[0].Record==itemId&&!beforeObjects.Any(i=>ReferenceEquals(i,bag.Items[0])):bag.Items.Count==0,name+" exact native retained copy or consumed without invented delivery");
        if(receipts is not [{Units:1} receipt]||receipt.Intake!=(kept?A.Route.AlreadyCountedNativeDelivered:A.Route.EligibleConsumedOnly))throw new Exception(name+" audit receipt denied");
        check(receipt.Cats==sale.Price&&audit.Take(receipt,w.Tick,w)&&!audit.Take(receipt,w.Tick,w),name+" exact one-use verified receipt");
    }
}