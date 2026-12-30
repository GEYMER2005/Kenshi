using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Security.Cryptography;
using LivingEconomyBridge.Meitou;
using Meitou.Simulation;
using Meitou.Data.Fcs;
using Meitou.Simulation.Items;
using Meitou.Simulation.Trading;
using System.Numerics;
using LivingEconomyBridge.ConnectedOrder;
using Meitou.Simulation.Movement;
using A=LivingEconomyBridge.Meitou.NativePaidFlowAudit052;
using V=LivingEconomyBridge.Meitou.CityFlowV2;

int count=0;void Check(bool ok,string name){if(!ok)throw new Exception(name);Console.WriteLine("PASS "+name);count++;}
var lineage="verified-independent-test-lineage";var cfg=new V.Scope(lineage,"v1-config",4,40,25,["city-b","city-a"],["item"]);
var authority=new object();var boot=new V.Clock(100,14400);var bootProof=new V.Checkpoint(lineage,0,0,14400);
var old=new CityFlow(4,40,25);old.Commit("city-a","item",4,20);old.Commit("city-b","item",3,-5);
var oldBytes=old.Serialize(cfg.V1Signature);
var book=new V(cfg);
Check(book.MigrateV1(new MemoryStream(oldBytes),boot,bootProof)&&book.ReceiptCount==0&&book.Factor("city-a","item",4)==old.Factor("city-a","item",4)&&book.Factor("city-b","item",4)==old.Factor("city-b","item",4),"v1 closed baseline retains exact positive/negative pressure without receipts");
Check(old.Serialize(cfg.V1Signature).SequenceEqual(oldBytes),"v1 source untouched");
Check(!new V(cfg).MigrateV1(new MemoryStream(oldBytes),boot,bootProof with{Lineage="wrong"}),"external lineage mismatch");
Check(!new V(cfg).MigrateV1(new MemoryStream(oldBytes),new(100,7200),bootProof with{LogicalSeconds=7200}),"future v1 baseline refused");
Check(!new V(cfg).MigrateV1(new MemoryStream(oldBytes[..^1]),boot,bootProof),"corrupt v1 denied");
A.Receipt Sale(long tick,long hour,int buyer=20,int seller=17)=>new("city-a","item",tick,hour,buyer,seller,new CharacterId(110,0),"grid",new string('A',64),1,730,A.Route.EligibleConsumedOnly);
(A Issuer,A.Receipt Ticket) Issue(A.Receipt shape,object auth)
{
    var actor=shape.Actor;var bag=new Inventory(6,2);var grid=new Inventory(6,2);
    var unit=new ItemInstance{Record=shape.Item,Name="test",Type=FcsRecordType.Item,Quantity=3,Width=1,Height=1,StackLimit=10,Section="main",Charges=1,MaxCharges=1};
    grid.Items.Add(unit);
    var binding=new A.Binding(shape.Town,"home",shape.Grid,9,shape.Buyer,shape.Seller,actor,[actor],
        auth,new(),new(),new(),bag,new Dictionary<string,Inventory>{{shape.Grid,grid}});
    var prior=A.Capture(shape.Tick-1,shape.Hour,binding,Vector3.Zero,shape.Tick,1300,10310,750)!;
    unit.Quantity--;bool delivered=shape.Intake==A.Route.AlreadyCountedNativeDelivered;if(delivered)bag.Items.Add(unit.WithQuantity(1));
    var after=A.Capture(shape.Tick,shape.Hour,binding,Vector3.Zero,shape.Tick,1300-shape.Cats,10310+shape.Cats,750)!;
    var end=A.Capture(shape.Tick,shape.Hour,binding,Vector3.Zero,shape.Tick+600,1300-shape.Cats,10310+shape.Cats,750)!;
    var sale=new TradeSale(shape.Tick,TradeSaleKind.Shopping,shape.Item,1,shape.Cats,new TradeParty(actor,shape.Buyer,9),new TradeParty(CharacterId.None,shape.Seller,9),shape.Grid,delivered,false);
    var issuer=new A();if(!issuer.Begin(prior.Tick,[prior]))throw new Exception("SDK candidate arm");
    issuer.Callback(sale);return (issuer,issuer.Close(shape.Tick,[(after,end)]).Single());
}
V.Decision Native(V sink,object auth,V.Clock clock,A.Receipt shape)
{
    // All qualifying synthetic cases run through actual SDK inventory/callback cut verifier.
    var p=Issue(shape,auth);return sink.Native(auth,clock,p.Ticket,p.Issuer);
}
var at=new V.Clock(101,14401);
Check(Native(book,authority,at,Sale(101,4))==V.Decision.Refused,"before actual live bootstrap no intake");
Check(book.StartLive(authority,boot,book.SavedCheckpoint!.Value)&&!book.StartLive(authority,boot,bootProof),"one actual warm generation");
Check(Native(book,authority,boot,Sale(100,4))==V.Decision.Refused&&Native(book,new object(),at,Sale(101,4))==V.Decision.Refused,"startup tick and wrong world authority denied");
var before=book.Serialize()!;
Check(Native(book,authority,at,Sale(101,4) with{Intake=A.Route.AlreadyCountedNativeDelivered})==V.Decision.AlreadyCountedNativeDelivered&&book.Serialize()!.SequenceEqual(before),"retained already counted path not applied");
Check(Native(book,authority,at,Sale(101,4))==V.Decision.Applied&&book.ReceiptCount==1&&book.Factor("city-a","item",4)==1.13125m,"consumed paid +1 at actual SDK receipt shape");
var saved=book.Serialize()!;
Check(Native(book,authority,at,Sale(101,4))==V.Decision.ReplayOrConflict&&Native(book,authority,at,Sale(101,4) with{Cats=731})==V.Decision.ReplayOrConflict&&book.Serialize()!.SequenceEqual(saved),"same key duplicate/conflicting money atomically refused");
var freshTicket=Issue(Sale(101,4,91,92),authority);
Check(book.Native(authority,at,freshTicket.Ticket with{},freshTicket.Issuer)==V.Decision.Refused&&book.Serialize()!.SequenceEqual(saved),"same-looking DTO clone cannot consume native ticket");
Check(!new A().Take(freshTicket.Ticket,101,authority),"new observer cannot consume old warm native receipt");
Check(Native(book,authority,at,Sale(101,4,30,17))==V.Decision.ReplayOrConflict,"same payee different buyer native same tick refused");
Check(Native(book,authority,at,Sale(101,4,31,32))==V.Decision.Applied,"disjoint native same tick accepted");
Check(Native(book,authority,new(101,14402),Sale(101,4,33,34))==V.Decision.Refused,"same tick changing logical clock denied");
Check(Native(book,authority,new(102,14399),Sale(102,3))==V.Decision.Refused&&Native(book,authority,new(102,14402),Sale(101,4))==V.Decision.Refused,"clock regression and stale receipt denied");
Guid order=Guid.Parse("bd89bd26-df01-49cf-9609-5a757adcebb7");
string LebKey(Guid id)=>Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new{kind="LEB-physical-delivery-v1",lineage,id}))));
var now=new V.Clock(102,14402);var leb=new V.Delivery(lineage,order,LebKey(order),7,now,"city-a","item",2,80);
before=book.Serialize()!;int taken=0;
Check(book.Leb(authority,now,leb with{ReceiptId=new string('B',64)},()=>{taken++;return true;})==V.Decision.Refused&&taken==0&&book.Serialize()!.SequenceEqual(before),"wrong order key refused before ticket take");
Check(book.Leb(authority,now,leb,()=>false)==V.Decision.Refused&&book.Serialize()!.SequenceEqual(before),"missing live one-use authorization makes no change");
Check(book.Leb(authority,now,leb,()=>{taken++;Check(!book.Advance(authority,now),"reentrant mutation forbidden");return true;})==V.Decision.Applied&&taken==1&&book.ReceiptCount==3,"exact durable order key committed once");
saved=book.Serialize()!;var checkpoint=book.SavedCheckpoint!.Value;
Check(book.Leb(authority,now,leb,()=>{taken++;return true;})==V.Decision.ReplayOrConflict&&taken==1&&book.Serialize()!.SequenceEqual(saved),"durable order replay denied before consuming authorization");
var reloaded=new V(cfg);
Check(reloaded.Restore(new MemoryStream(saved),checkpoint,now)&&reloaded.Serialize()!.SequenceEqual(saved),"complete canonical roundtrip at independently matched save checkpoint");
Check(Native(reloaded,authority,now,Sale(102,4))==V.Decision.Refused,"cold cannot ingest a native historical callback");
var other=new object();var newBoot=new V.Clock(0,14402);
Check(reloaded.StartLive(other,newBoot,checkpoint),"actual post-load generation reset permitted at same durable clock");
Check(reloaded.Leb(other,new(1,14403),leb with{At=new(1,14403)},()=>{taken++;return true;})==V.Decision.ReplayOrConflict&&taken==1,"same LEB receipt durable across native tick reset, no take");
Check(Native(reloaded,other,new(1,14403),Sale(101,4))==V.Decision.Refused,"stale prior native tick cannot be replayed as current");
Check(reloaded.Advance(other,new(2,28800))&&reloaded.Factor("city-a","item",8)==1m&&reloaded.ReceiptCount==3,"pressure expired but all receipt keys retained");
Check(reloaded.Leb(other,new(3,28801),leb with{At=new(3,28801)},()=>true)==V.Decision.ReplayOrConflict,"expired pressure does not evict replay protection");
Check(!new V(cfg).Restore(new MemoryStream(saved),checkpoint with{PayloadSha256=new string('A',64)},now),"external native checkpoint payload hash mismatch denied");
Check(!new V(cfg).Restore(new MemoryStream(saved),checkpoint with{Revision=checkpoint.Revision+1},now),"old valid payload rejected against newer verified revision");
Check(!new V(cfg).Restore(new MemoryStream(saved),checkpoint,new(102,14403)),"clock mismatch refused");
Check(!new V(cfg with{Lineage="other-lineage"}).Restore(new MemoryStream(saved),checkpoint,now),"other lineage refused");
Check(!new V(cfg with{Retention=5}).Restore(new MemoryStream(saved),checkpoint,now),"changed scope/coefficients refused");
Check(!new V(cfg).Restore(new MemoryStream(saved[..^1]),checkpoint,now),"truncated checksum/payload denied");
Check(!new V(cfg).Restore(new MemoryStream(saved.Concat(new byte[]{1}).ToArray()),checkpoint,now),"extra bytes denied");
// Resign malformed payloads and simulate matching independent archive SHA to test structural gates.
byte[] Tamper(Action<JsonObject> edit)
{
    var dom=JsonNode.Parse(saved.AsSpan(32))!.AsObject();edit(dom["State"]!.AsObject());
    byte[] body=Encoding.UTF8.GetBytes(dom.ToJsonString());return SHA256.HashData(body).Concat(body).ToArray();
}
bool RejectedTamper(Action<JsonObject> edit)
{
    byte[] altered=Tamper(edit);return !new V(cfg).Restore(new MemoryStream(altered),checkpoint with {PayloadSha256=Convert.ToHexString(SHA256.HashData(altered))},now);
}
Check(RejectedTamper(s=>s["Aggregate"]!.AsArray()[0]!["Units"]=99),"aggregate disagreement rejected even with recomputed checksum");
Check(RejectedTamper(s=>s["Entries"]!.AsArray().Add(s["Entries"]!.AsArray()[0]!.DeepClone())),"duplicate persisted receipt refused");
Check(RejectedTamper(s=>s["Entries"]!.AsArray()[0]!["LogicalSeconds"]=999999),"future persisted receipt refused");
Check(RejectedTamper(s=>s["Entries"]!.AsArray()[0]!["Key"]=new string('F',64)),"receipt-key mismatch refused");
var cap=new V(cfg);Check(cap.InitializeEmpty(boot,bootProof)&&cap.StartLive(authority,boot,cap.SavedCheckpoint!.Value),"empty exact lineage bootstrap");
var huge=leb with{Units=100000};
Check(cap.Leb(authority,now,huge,()=>true)==V.Decision.Applied,"exact maximal bucket");
before=cap.Serialize()!;
Check(Native(cap,authority,now,Sale(102,4))==V.Decision.Refused&&cap.Serialize()!.SequenceEqual(before),"aggregate overflow leaves receipt and aggregate jointly unchanged");
var tiny=new V(cfg with{ReceiptLimit=2});
Check(tiny.InitializeEmpty(boot,bootProof)&&tiny.StartLive(authority,boot,tiny.SavedCheckpoint!.Value),"small configured receipt cap");
Check(Native(tiny,authority,at,Sale(101,4))==V.Decision.Applied&&tiny.Leb(authority,now,leb,()=>true)==V.Decision.Applied,"two receipts fill configured persistent cap");
Check(tiny.Advance(authority,new(103,28800))&&tiny.ReceiptCount==2&&tiny.Factor("city-a","item",8)==1m,"cap survives expired buckets");
before=tiny.Serialize()!;
Check(Native(tiny,authority,new(104,28801),Sale(104,8))==V.Decision.Refused&&tiny.Serialize()!.SequenceEqual(before),"full receipt cap refuses new receipt, no unsafe eviction");
Check(tiny.Leb(authority,new(104,28801),leb with{At=new(104,28801)},()=>true)==V.Decision.ReplayOrConflict,"full cap still recognizes durable replay");
var corrupt=new V(cfg);Check(!corrupt.Restore(new MemoryStream(saved[..^1]),checkpoint,now)&&!corrupt.InitializeEmpty(now,new(lineage,0,0,now.LogicalSeconds))&&corrupt.Serialize() is null,"corrupt cold restore latches refusal, never falls back to empty");
var sealedState=tiny.Seal()!;Check(sealedState.Payload.SequenceEqual(tiny.Serialize()!)&&sealedState.Checkpoint==tiny.SavedCheckpoint,"payload and watermark sealed from same atomic state");
// Actual typed delivery bridge rejects an otherwise well-shaped receipt with no live issuer pickup.
using var w=new World(new WorldSettings(),new OpenGroundWalkability((_,_)=>0),[]);
using var w2=new World(new WorldSettings(),new OpenGroundWalkability((_,_)=>0),[]);
var scopeB=new BusinessCustodyEnvelope.Scope(lineage,51,[new("biz","counter","owner","depot",41)]);
var fence=new FencedBusinessTransactions(Path.GetFullPath("test-qa-save"),scopeB);
var issuerB=new NativeEconomySettlementReceipt052(w,fence,Path.GetFullPath("test-qa-save"));
var coldClock=new V.Clock(w.Tick,(long)Math.Floor(w.GameHours*3600.0));
var shapeB=new NativeEconomySettlementReceipt052.Receipt(LebKey(order),lineage,order,7,w.Tick,coldClock.LogicalSeconds,
    "city-a","biz","counter","owner","item",new string('A',64),1,80,80,51,41,71,new("depot","machine","owner",201),
    100,20,1000,1080);
var coldSink=new V(cfg);
Check(coldSink.InitializeEmpty(coldClock,new(lineage,0,0,coldClock.LogicalSeconds)),"actual SDK scratch world seeded no save");
Check(CityFlowV2SettlementBridge052.Apply(coldSink,w2,issuerB,shapeB)==V.Decision.Refused&&
    CityFlowV2SettlementBridge052.Apply(coldSink,w,issuerB,shapeB)==V.Decision.Refused&&coldSink.ReceiptCount==0,
    "typed issuer refuses wrong world/cold/no proven live pickup, no pressure");
Console.WriteLine($"PASS {count} deterministic v2 serialization/lineage/receipt checks. No real save writes, native event mount or pricing mutation.");
