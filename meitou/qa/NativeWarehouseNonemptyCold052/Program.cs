using System.Numerics;
using Meitou.Data.Fcs;
using Meitou.Data.Gameplay.Construction;
using Meitou.Data.Save;
using Meitou.Data.World;
using Meitou.Simulation.Items;
using Meitou.Simulation.Production;
using LebQa.Warehouse;
using static LebQa.Warehouse.Identity;
if(args.Length!=0)
{
    if(args.Length!=2||args[0]!="--emit-mod")throw new ArgumentException("Only explicit code-mod output");
    string path=Path.GetFullPath(args[1]);
    if(!path.StartsWith(@"D:\Kenshi-LEB-Test\WarehouseProductCold052-Package-",StringComparison.Ordinal)||
        Path.GetFileName(path)!="LEBWarehouseProductCold052QA.mod"||File.Exists(path))throw new InvalidOperationException("Wrong private output");
    var fcs=new FcsFile{FileType=(FcsFileType)16,Author="LEB QA",Description="Passive native nonempty cold warehouse",Version=1,NextId=18205590};
    FcsWriter.WriteFile(fcs,path);
    if(FcsReader.ReadFile(path).Records.Count!=0)throw new InvalidOperationException("Unexpected code-only FCS content");
    Console.WriteLine("PASS empty code-only FCS");return;
}
int n=0;
void Check(bool ok,string s){if(!ok)throw new Exception(s);Console.WriteLine("PASS "+s);n++;}
var at=new Vector3(56500,970,-93965);var k=new Key("world","town","town-r","owner",WorldLayout.ZoneOf(at.X,at.Z),"inst","record",at,"state",6,3);
var p=new Permit(k,"warm",true);
var data=new MachineData{Id=k.Record,Name="scratch",Function=2,HasInventory=true,StorageWidth=6,StorageHeight=3};
Binding Native(Permit permit,int quantity=1,string product="sku",string material="")
{
    var g=new Inventory(6,3);
    if(quantity>0)g.Items.Add(new ItemInstance{Record=product,Quantity=quantity,Width=1,Height=1,MaterialId=material});
    var m=new Machine{Site=k.MachineKey,Data=data,Position=at,Storage=g};return new(permit,m,g);
}
var warmBinding=Native(p);var warm=NonemptyCold.Observe(warmBinding,"sku","nonce-warm",120)??throw new Exception("warm variant invalid");
var cold=NonemptyCold.Observe(Native(p with{Generation="cold"}),"sku","nonce-cold",125)??throw new Exception("cold variant invalid");
var scratch=new SaveFile();var inv=new FcsRecord{Type=(int)FcsRecordType.InventoryState,StringId="inv"};scratch.Records.Add(inv);
SaveInventory.Replace(scratch,inv,Meitou.Simulation.Saving.SavedKit.FromInventory(warmBinding.Grid),id=>"item-"+id);
var r=scratch.Records.Single(x=>x.RecordType==FcsRecordType.InventoryItemState);r.Strings["section"]="backpack_content";
var seal=new string((char)65,64);
Disk DiskOf()=>new(k,seal,true,false,SaveInventory.Read(scratch,inv).ToArray(),"nonempty-disk-only");
var disk=DiskOf();
Check(NonemptyCold.DiskMatches(warm,disk),"native serialized row exactly matches warm");
Check(NonemptyCold.ColdMatches(warm,cold,disk,seal),"new generation same exact native variant/count/cell");
Check(NonemptyCold.Observe(Native(p,0),"sku","nonce",0) is null,"empty grid cannot arm");
Check(NonemptyCold.Observe(Native(p,2),"sku","nonce",0) is null,"double cargo cannot arm");
Check(!NonemptyCold.ColdMatches(warm,cold with{Generation="warm"},disk,seal),"same generation");
Check(!NonemptyCold.ColdMatches(warm,cold with{RuntimeNonce=warm.RuntimeNonce},disk,seal),"same runtime nonce");
Check(!NonemptyCold.ColdMatches(warm,cold,disk,new string((char)66,64)),"wrong source tree seal");
r.Strings["material sid"]="changed";Check(!NonemptyCold.DiskMatches(warm,DiskOf()),"native different material rejected");
r.Strings["material sid"]="";r.Ints["quantity"]=2;Check(!NonemptyCold.DiskMatches(warm,DiskOf()),"native duplicate quantity rejected");
Check(!NonemptyCold.DiskMatches(warm,disk with{Site=k with{Owner="foreign"}}),"wrong owner");
Check(!NonemptyCold.DiskMatches(warm,disk with{Items=[]}),"missing physical row");
Check(!NonemptyCold.ColdMatches(warm,cold with{Digest=new string((char)66,64)},disk,seal),"different runtime variant");
Console.WriteLine($"{n} detached actual SDK checks");
