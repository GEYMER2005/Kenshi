using System.Numerics;
using System.Reflection;
using Meitou.Data.Fcs;
using Meitou.Data.Gameplay.Ai;
using Meitou.Data.Gameplay.Construction;
using Meitou.Simulation;
using Meitou.Simulation.Ai;
using Meitou.Simulation.Factions;
using Meitou.Simulation.Items;
using Meitou.Simulation.Population;
using Meitou.Simulation.Production;
using Meitou.Simulation.Trading;
using LebQa.Caravan;
using static LebQa.Caravan.Candidate;
int n=0;
void Check(bool ok,string s){if(!ok)throw new Exception(s);Console.WriteLine("PASS "+s);n++;}
var o=new Town("origin","town-a","merchant-faction",1);
var dest=new Town("destination","town-b","merchant-faction",2);
var s=new Scope("lineage","warm","merchant-faction",o,dest,"recipient","merchant-faction","sku",false,true);
AiPackage pack=new(){Id="modded-merchant-package",Name="scratch",Signal=16,Roles=[[],[],[],[],[]]};
Squad MakeSquad(int id,int faction,int platoonId,out Blackboard board)
{
    board=new Blackboard([new SlottedPackage(0,pack)]);board.Update();
    var crew=new Squad{Id=id,TemplateId="arbitrary-modded-caravan",Faction=faction,PlatoonId=platoonId,Ai=board,
        Shop=new Shop{Terms=Trader.None,UsesBags=true},Money=123};
    return crew;
}
Member MakeMember(int slot,int sid,ulong lasting,int town,int count=3,bool pack=true,string sku="sku")
{
    var c=new CharacterCold{RecordId="arbitrary-native-merchant",Faction=7,SquadId=sid,SlaveOwner=-1,StatusTown=CampaignTown.OfSite(town),Inventory=new Inventory()};
    // Detached only: seed test durable IDs with exact native setter; no live actor or GetOrGive.
    typeof(CharacterCold).GetProperty("LastingId")!.SetValue(c,new LastingId(lasting));
    if(pack){
        var bag=new Inventory(6,3);bag.Items.Add(new ItemInstance{Record=sku,Type=FcsRecordType.Item,Quantity=count,Width=1,Height=1});
        c.Inventory.Items.Add(new ItemInstance{Record="native-pack",Quantity=1,Section="backpack_attach",Contents=bag});
    }
    return new(new CharacterId(slot,0),c,new Vector3(slot,1,1),true);
}
void Attach(Squad crew,Member[] members){foreach(var m in members)crew.Members.Add(m.Id);crew.Leader=members[0].Id;}
var crew=MakeSquad(5,7,9,out var board);
var members=new[]{MakeMember(1,5,111,1),MakeMember(2,5,222,1,2)};
Attach(crew,members);
var platoon=new Platoon{Id=9,Origin=1,TemplateId=crew.TemplateId,Key=5,Faction=7,SquadId=5,State=PlatoonState.Loaded};
board.InTown=CampaignTown.OfSite(1);board.Destination=CampaignTown.None;board.TraderLeft=CampaignTown.None;
var origin=Observe(crew,platoon,members,s.CarrierOwner,1,100,false)??throw new Exception("origin refusal");
Check(board.CurrentClass==PackageClass.WanderingTrader&&OriginEligible(s,origin),"native arbitrary trader package and physical origin");
Check(!OriginEligible(s with{Enabled=false},origin),"default off");
Check(!OriginEligible(s with{Origin=o with{Owner="foreign"}},origin),"foreign owner without explicit consent");
Check(OriginEligible(s with{Origin=o with{Owner="foreign"},CrossOwnerConsent=true},origin),"explicit cross-owner nomination only");
Check(!OriginEligible(s with{Destination=o},origin),"same town not freight");
foreach(var m in members)m.Cold.StatusTown=CampaignTown.None;
board.InTown=CampaignTown.None;board.TraderLeft=CampaignTown.OfSite(1);board.Destination=CampaignTown.OfSite(2);board.TraderState=0;
var traveled=members.Select(m=>m with{Position=m.Position+new Vector3(3,0,0)}).ToArray();
var travel=Observe(crew,platoon,traveled,s.CarrierOwner,-1,101,false)??throw new Exception("travel refusal");
Machine M(params InputSlot[] slots)=>new(){Site=s.Recipient,Data=new MachineData{Id="arbitrary-recipe",Name="scratch",Function=4},Inputs=slots};
var machine=M(new InputSlot(new RecipeInput("sku",10,.25f)));
var demand=Recipe(dest,dest.Owner,s.Recipient,machine,s.Sku,101,2)??throw new Exception("recipe refusal");
var offer=Bind(s,origin,travel,demand,true,false)??throw new Exception("offer refusal");
Check(offer.Available==5&&offer.Proposed==5&&offer.Durable,"actual native fractional recipe demand, two physical packers, offer only");
Check(Propose(o,dest,origin,travel) is {SkuCandidates:["sku"]},"data-driven native route and SKU proposal without permit");
Check(Propose(o,dest,origin,travel with{Target=8}) is null,"data-driven route rejects wrong native target");
Check(Propose(o,dest,origin,travel with{Leader=origin.Leader}) is null,"blackboard change alone not physical departure");
Check(Bind(s,origin,travel,demand with{Kind="shop",WitnessLot=null},true,false) is null,"shop fit must witness actual carried object");
Check(Bind(s,origin,travel,demand with{Kind="shop",Room=1,WitnessLot=travel.Rows[0].Item},true,false) is not null,"shop candidate ties actual carried unit");
Check(!ReferenceEquals(machine,crew),"recipient and carrier independent");
var journey=new Journey(s);Check(journey.Step(origin,false)&&journey.Step(travel,false)&&journey.Nominate(demand) is not null,"adjacent native journey state binds");
var missed=new Journey(s);Check(missed.Step(origin,false)&&!missed.Step(travel with{Tick=102},false)&&missed.Nominate(demand) is null,"actual intervening tick gap closes journey");
var confounded=new Journey(s);Check(confounded.Step(origin,false)&&!confounded.Step(travel,true)&&confounded.Nominate(demand) is null,"actual event confound closes journey");
Check(Bind(s,origin,travel,demand with{SlotNative=travel.Rows[0].Grid},true,false) is null,"recipient grid aliases carrier pack");
Check(Bind(s,origin,travel,demand with{Tick=100},true,false) is null,"stale demand rejected");
Check(Bind(s,origin,travel,demand with{Owner="foreign"},true,false) is null,"wrong recipient owner");
Check(Bind(s,origin,travel,demand with{Site="decoy"},true,false) is null,"wrong same recipe site");
Check(Bind(s,origin,travel with{Target=3},demand,true,false) is null,"native destination changed");
Check(Bind(s,origin,travel with{Left=3},demand,true,false) is null,"native origin changed");
Check(Bind(s,origin,travel with{Geo=3},demand,true,false) is null,"intermediate town not accepted");
Check(Bind(s,origin,travel,demand,false,false) is null,"unobserved gap rejected");
Check(Bind(s,origin,travel,demand,true,true) is null,"trade/refill confound rejected");
Check(Recipe(dest,dest.Owner,s.Recipient,M(new InputSlot(new RecipeInput("sku",10,1)),new InputSlot(new RecipeInput("sku",10,2))),s.Sku,101,2) is null,"multiple native compatible slots rejected");
Check(Recipe(dest,dest.Owner,s.Recipient,M(new InputSlot(new RecipeInput("other",10,1))),s.Sku,101,2) is null,"wrong recipe SKU");
Check(Recipe(dest,dest.Owner,s.Recipient,M(new InputSlot(new RecipeInput("sku",10,0))),s.Sku,101,2) is null,"zero demand rate");
members[0].Cold.Inventory!.Backpack!.Contents!.Items[0].Quantity=4;
var changed=Observe(crew,platoon,members,s.CarrierOwner,-1,102,false)!;
Check(Bind(s,origin,changed,demand with{Tick=102},true,false) is null,"cargo quantity mutated");
members[0].Cold.Inventory!.Backpack!.Contents!.Items[0].Quantity=3;
platoon.Held=true;Check(Observe(crew,platoon,members,s.CarrierOwner,-1,102,false) is null,"held platoon not natural");platoon.Held=false;
platoon.ModSpawned=true;Check(Observe(crew,platoon,members,s.CarrierOwner,-1,102,false) is null,"mod-born excluded");platoon.ModSpawned=false;
members[0].Cold.SlaveState=1;Check(Observe(crew,platoon,members,s.CarrierOwner,-1,102,false) is null,"captive excluded");members[0].Cold.SlaveState=0;
string sha=new((char)65,64);
Check(Seal(offer,sha,false) is null,"no actual archive seal without independently verified save");
var seal=Seal(offer,sha,true)??throw new Exception("seal refused");
var crew2=MakeSquad(51,7,91,out var board2);
var members2=new[]{MakeMember(10,51,111,2),MakeMember(11,51,222,2,2)};Attach(crew2,members2);
var platoon2=new Platoon{Id=91,Origin=1,TemplateId=crew2.TemplateId,Key=99,Faction=7,SquadId=51,State=PlatoonState.Loaded};
board2.InTown=CampaignTown.OfSite(2);board2.Destination=CampaignTown.None;
var cold=Observe(crew2,platoon2,members2,s.CarrierOwner,2,200,false)!;
var rebound=Restore(seal,cold,s.Lineage,"cold",sha,o,dest,true);
Check(!Restore(seal,cold,s.Lineage,"cold",sha,o,dest,false).PhysicalCargo,"unverified archive cold refusal");
Check(rebound.PhysicalCargo&&!rebound.FreshNativeRoute,"new native IDs/refs, same durable cargo only");
Check(!Restore(seal,cold,s.Lineage,"warm",sha,o,dest,true).PhysicalCargo,"same generation rejected");
Check(!Restore(seal,cold,s.Lineage,"cold",new string((char)66,64),o,dest,true).PhysicalCargo,"wrong sealed tree");
Check(!Restore(seal,cold,s.Lineage,"cold",sha,o,dest with{Owner="changed"},true).PhysicalCargo,"cold changed owner");
Check(!Restore(seal,cold with{Money=124},s.Lineage,"cold",sha,o,dest,true).PhysicalCargo,"cold purse changed");
Check(!Restore(seal,cold with{Rows=[]},s.Lineage,"cold",sha,o,dest,true).PhysicalCargo,"cold missing cargo");
var wildCrew=MakeSquad(6,7,-1,out var wildBoard);var wildMember=MakeMember(3,6,0,1);Attach(wildCrew,[wildMember]);wildBoard.InTown=CampaignTown.OfSite(1);
var wild=Observe(wildCrew,null,[wildMember],s.CarrierOwner,1,105,true)!;
Check(wild.NativeWild&&!wild.Durable&&OriginEligible(s,wild),"real direct wild squad observation only");
Check(Observe(wildCrew,null,[wildMember],s.CarrierOwner,1,105,false) is null,"unregistered direct squad not assumed wild");
Check(NativeRead.ShopAccessorShape,"exact audited native Shops accessor shape");
Console.WriteLine($"{n} actual detached SDK and pure candidate checks");
