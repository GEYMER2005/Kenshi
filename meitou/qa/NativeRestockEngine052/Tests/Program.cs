using Meitou.Data.Gameplay.Construction;
using System.Reflection;
using System.Reflection.Emit;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using Machine=Meitou.Simulation.Production.Machine;
using Meitou.Simulation;
using Meitou.Simulation.Items;
using Meitou.Simulation.Production;
using Meitou.Simulation.Trading;
using static Meitou.Simulation.Trading.TradeSystem;

int n=0;
void Check(bool ok,string s){if(!ok)throw new Exception(s);Console.WriteLine("PASS "+s);n++;}
Check(RestockQaCompiled,"native compile-gated seam enabled");
if(args.Length!=1)throw new Exception("disabled engine path missing");
using(var pe=new PEReader(File.OpenRead(args[0])))
{
    var md=pe.GetMetadataReader();
    var methods=md.MethodDefinitions.Select(md.GetMethodDefinition).Select(m=>md.GetString(m.Name)).ToArray();
    Check(!methods.Any(m=>m.Contains("RestockQa",StringComparison.Ordinal)),"actual disabled engine contains no QA methods");
}
var opcode=typeof(OpCodes).GetFields(BindingFlags.Public|BindingFlags.Static).Where(f=>f.FieldType==typeof(OpCode))
    .Select(f=>(OpCode)f.GetValue(null)!).ToDictionary(o=>unchecked((ushort)o.Value));
string[] Calls(string name)
{
    var m=typeof(TradeSystem).GetMethod(name,BindingFlags.NonPublic|BindingFlags.Instance)!;
    byte[] bytes=m.GetMethodBody()!.GetILAsByteArray()!;var names=new List<string>();
    for(int i=0;i<bytes.Length;)
    {
        ushort op=bytes[i++];if(op==0xfe)op=(ushort)(0xfe00|bytes[i++]);
        var code=opcode[op];int size=code.OperandType switch{
            OperandType.InlineNone=>0,OperandType.ShortInlineBrTarget or OperandType.ShortInlineI or OperandType.ShortInlineVar=>1,
            OperandType.InlineVar=>2,OperandType.InlineI8 or OperandType.InlineR=>8,
            OperandType.InlineSwitch=>checked(4+4*BitConverter.ToInt32(bytes,i)),
            OperandType.InlineMethod or OperandType.InlineField or OperandType.InlineType or OperandType.InlineTok or OperandType.InlineSig or
            OperandType.InlineString or OperandType.InlineI or OperandType.InlineBrTarget or OperandType.ShortInlineR=>4,
            _=>throw new Exception("unsupported IL operand")};
        if(code.OperandType==OperandType.InlineMethod)names.Add(m.Module.ResolveMethod(BitConverter.ToInt32(bytes,i))!.Name);
        i+=size;
    }
    return names.ToArray();
}
var refill=Calls("RefillBuilding");
int gate=Array.IndexOf(refill,"RestockQaBeforeClear");
Check(gate>=0&&gate<Array.IndexOf(refill,"OpenBoxes")&&gate<Array.IndexOf(refill,"ClearBoxes")&&gate<Array.IndexOf(refill,"Roll")&&gate<Array.IndexOf(refill,"SetPurse"),"actual enabled native preclear call precedes unlock clear roll purse");
var outer=Calls("Refill");
Check(Array.IndexOf(outer,"RefillBuilding")<Array.IndexOf(outer,"Schedule")&&Array.IndexOf(outer,"Schedule")<Array.IndexOf(outer,"RestockQaObserveGenesis"),"actual native successful scheduling then genesis witness");
var scope=new RestockQaScope("town","town-record","owner","home","template",["sku","other"],["townwork:source"],true);
Check(RestockQaCatalogueCheck(scope,["other","sku"]),"complete actual catalogue exact");
Check(!RestockQaCatalogueCheck(scope with{Catalogue=["sku"]},["sku","other"]),"partial mixed catalogue refused");
Check(!RestockQaCatalogueCheck(scope with{WholePurseAuthorized=false},["sku","other"]),"purse authority required");
Check(!RestockQaCatalogueCheck(scope with{SourceSites=[]},["sku","other"]),"explicit source site permit required");
Check(!RestockQaCatalogueCheck(scope with{Catalogue=["sku","sku"]},["sku"]),"duplicate permit SKU refused");
Check(RestockQaGate(false,true,true,true,true)==RestockQaDecision.Vanilla,"unrelated scope native");
Check(RestockQaGate(true,false,true,true,true)==RestockQaDecision.Vanilla,"genesis only or incomplete authentic receipt native");
Check(RestockQaGate(true,true,false,true,true)==RestockQaDecision.Wait,"scope evidence incomplete waits");
Check(RestockQaGate(true,true,true,false,true)==RestockQaDecision.Wait,"not due");
Check(RestockQaGate(true,true,true,true,false)==RestockQaDecision.Wait,"held/open native window");
Check(RestockQaGate(true,true,true,true,true)==RestockQaDecision.Suppress,"exact fully enrolled periodic suppression");
ItemInstance Item(string sku,int quantity=1)=>new(){Record=sku,Quantity=quantity};
(Inventory Source,Inventory Bag,Inventory Dest,ItemInstance Token,Machine Machine) Fixture()
{
    var a=new Inventory(6,3);var b=new Inventory(6,3);var c=new Inventory(6,3);
    var token=Item("sku");a.Items.Add(token);a.Items.Add(Item("source-keep"));b.Items.Add(Item("bag-keep"));c.Items.Add(Item("shop-keep"));
    var m=new Machine{Site="source",Data=new MachineData{Id="storage",Name="scratch",Function=2,HasInventory=true},Storage=a};
    return(a,b,c,token,m);
}
var f=Fixture();
var actor=new CharacterId(3,0);
var t=RestockQaDelivery.Begin(10,100,actor,f.Machine,f.Source,f.Bag,f.Dest,f.Token)??throw new Exception("native before receipt refused");
f.Source.Items.Remove(f.Token);f.Bag.Items.Add(f.Token);
Check(t.Picked(10,100),"native detached exact same object pickup");
Check(t.BeforePut(20,100),"native detached same carried object before put");
f.Bag.Items.Remove(f.Token);f.Dest.Items.Add(f.Token);
Check(t.Put(20,100),"native detached exact same object deposit");
Check(!t.Put(20,100),"no replay");
Check(f.Source.Items.Count==1&&f.Bag.Items.Count==1&&f.Dest.Items.Count==2&&ReferenceEquals(f.Dest.Items[1],f.Token),"actual physical objects and counts preserved");
var bad=Fixture();var badTicket=RestockQaDelivery.Begin(10,100,actor,bad.Machine,bad.Source,bad.Bag,bad.Dest,bad.Token)!;
bad.Bag.Items.Add(bad.Token);Check(!badTicket.Picked(10,100),"duplicate source+carrier refused");
bad=Fixture();badTicket=RestockQaDelivery.Begin(10,100,actor,bad.Machine,bad.Source,bad.Bag,bad.Dest,bad.Token)!;
bad.Source.Items.Remove(bad.Token);bad.Bag.Items.Add(Item("sku"));Check(!badTicket.Picked(10,100),"copy rather than actual token refused");
bad=Fixture();badTicket=RestockQaDelivery.Begin(10,100,actor,bad.Machine,bad.Source,bad.Bag,bad.Dest,bad.Token)!;
bad.Source.Items.Remove(bad.Token);bad.Bag.Items.Add(bad.Token);Check(!badTicket.Picked(11,100),"nonadjacent pickup refused");
bad=Fixture();badTicket=RestockQaDelivery.Begin(10,100,actor,bad.Machine,bad.Source,bad.Bag,bad.Dest,bad.Token)!;
bad.Source.Items.Remove(bad.Token);bad.Bag.Items.Add(bad.Token);Check(!badTicket.Picked(10,101),"real purse change refused");
bad=Fixture();badTicket=RestockQaDelivery.Begin(10,100,actor,bad.Machine,bad.Source,bad.Bag,bad.Dest,bad.Token)!;
bad.Source.Items.Remove(bad.Token);bad.Bag.Items.Add(bad.Token);Check(badTicket.Picked(10,100),"second detached pickup");
bad.Dest.Items.Add(Item("unexpected"));Check(!badTicket.BeforePut(20,100),"concurrent target receipt refused");
bad=Fixture();Check(RestockQaDelivery.Begin(10,100,actor,bad.Machine,bad.Source,bad.Source,bad.Dest,bad.Token) is null,"source and bag alias");
bad=Fixture();bad.Token.Quantity=2;Check(RestockQaDelivery.Begin(10,100,actor,bad.Machine,bad.Source,bad.Bag,bad.Dest,bad.Token) is null,"bulk unverified lot");
Console.WriteLine($"{n} native source detached scope/custody checks");
