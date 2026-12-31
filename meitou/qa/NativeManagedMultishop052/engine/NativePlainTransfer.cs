using System.Numerics;
using Meitou.Data.Fcs;
using Meitou.Data.World;
using Meitou.Simulation.Items;
using Meitou.Simulation.Factions;
using Meitou.Simulation.Locks;

// Detached primitive only. A trusted serial native host must independently verify actual
// actor, owner, authority, exact contact, actual source Machine.Storage, and all aliases.
// This primitive never credits an economy receipt or signs a route.
static class Deposit
{
    public record Scope(Inventory Source, Inventory Carrier, Inventory Bag, Fixture Counter, TownFixture Declared, string Building, int Owner, string Sku);
    public static bool Valid(Scope s) => s.Owner>=0 && s.Counter.Owner==s.Owner && s.Counter.Building==s.Building && s.Counter.Kind==FixtureKind.Container && s.Counter.Id==s.Declared.Id && s.Counter.RecordId==s.Declared.RecordId && s.Declared.SellsToShoppers && s.Counter.Lock is not {EffectivelyLocked:true} && s.Counter.Contents is {} g && g.Width==s.Declared.StorageWidth && g.Height==s.Declared.StorageHeight && !ReferenceEquals(g,s.Source) && !ReferenceEquals(g,s.Carrier) && !ReferenceEquals(g,s.Bag) && !ReferenceEquals(s.Source,s.Carrier) && !ReferenceEquals(s.Source,s.Bag) && !ReferenceEquals(s.Carrier,s.Bag) && ReferenceEquals(s.Carrier.Backpack?.Contents,s.Bag) && s.Carrier.Items.Count(x=>ReferenceEquals(x.Contents,s.Bag))==1;
    static bool Plain(ItemInstance i,string sku) => i.Record==sku && i.Type==FcsRecordType.Item && i.Quantity==1 && i.Contents is null && !i.Death && !i.Unique && !i.IsLocked && i.Lock is null && i.Mark==StolenMark.None && i.ItemFunction==0 && i.MaxCharges==1 && i.Charges==1 && i.Width>0 && i.Height>0;
    static int Occurs(Scope s,ItemInstance i)=>s.Source.All().Count(x=>ReferenceEquals(x,i))+s.Carrier.All().Count(x=>ReferenceEquals(x,i))+s.Counter.Contents!.All().Count(x=>ReferenceEquals(x,i));
    public sealed record Row(ItemInstance Ref,string Record, FcsRecordType Type,string Section,int X,int Y,int Quantity,string Material,string Company,int Level,int QualityBits,int ChargeBits,int MaxChargeBits, string Tags,StolenMark Mark,bool Death,bool Unique,bool Rotated,int Width,int Height,Inventory? Contents,string Crafter,string Clan,string Uniform,int Function);
    static Row State(ItemInstance i)=>new(i,i.Record,i.Type,i.Section,i.X,i.Y,i.Quantity,i.MaterialId,i.CompanyId,i.Level,BitConverter.SingleToInt32Bits(i.Quality),BitConverter.SingleToInt32Bits(i.Charges),BitConverter.SingleToInt32Bits(i.MaxCharges),i.Tags,i.Mark,i.Death,i.Unique,i.Rotated,i.Width,i.Height,i.Contents,i.Crafter,i.CrafterClan,i.Uniform,i.ItemFunction);
    static Row[] Rows(Inventory grid)=>grid.Items.Select(State).ToArray();
    public sealed record Prepared(Scope S,ItemInstance I,Inventory FromRoot,Inventory FromGrid,Inventory IntoRoot,Inventory IntoGrid,string Section,int X,int Y,long Seller,long Carrier,long OwnerMoney, Row[] SourceRows,Row[] BagRows,Row[] CounterRows,InventoryItemToken Token);
    static InventoryItemToken Token(Inventory root, ItemInstance i)=>new(Array.IndexOf(root.All().ToArray(),i),i.Record,i.Section,i.X,i.Y,i.Quantity,i.Quality){Tags=i.Tags};
    public static Prepared? Prepare(Scope s,ItemInstance i,bool deposit,long seller,long carrier,long ownerMoney)
    {
        if(!Valid(s)||!Plain(i,s.Sku)||Occurs(s,i)!=1)return null;
        var counter=s.Counter.Contents!;
        var from=deposit?s.Bag:s.Source; var root=deposit?s.Carrier:s.Source;
        var into=deposit?counter:s.Bag; var intoRoot=deposit?counter:s.Carrier;
        var section=deposit?"main":"backpack_content";
        if(!from.Items.Contains(i)||i.Section!=(deposit?"backpack_content":"main")||into.LimitOf(i)<1||!into.FindCell(section,i.Width,i.Height,out var x,out var y))return null;
        // Unlike HasRoomIn/AddTo, this expressly needs a free exact physical cell;
        // stacking would consume object identity. Also establish final counter space before pickup.
        if(!deposit&&!counter.FindCell("main",i.Width,i.Height,out _,out _))return null;
        return new(s,i,root,from,intoRoot,into,section,x,y,seller,carrier,ownerMoney,Rows(s.Source),Rows(s.Bag),Rows(counter),Token(root,i));
    }
    public static bool Execute(Prepared p,long seller,long carrier,long ownerMoney)
    {
        var s=p.S;var i=p.I; if(!Valid(s)||!Plain(i,s.Sku)||Occurs(s,i)!=1||seller!=p.Seller||carrier!=p.Carrier||ownerMoney!=p.OwnerMoney||!p.FromGrid.Items.Contains(i)||Token(p.FromRoot,i)!=p.Token||!Rows(s.Source).SequenceEqual(p.SourceRows)||!Rows(s.Bag).SequenceEqual(p.BagRows)||!Rows(s.Counter.Contents!).SequenceEqual(p.CounterRows)||!p.IntoGrid.IsFree(p.Section,p.X,p.Y,i.Width,i.Height))return false;
        var old=State(i); var ok=InventoryCommands.Transfer(p.FromRoot,p.Token,p.IntoRoot,p.Section,p.X,p.Y);
        if(!ok){if(State(i)!=old||!p.FromGrid.Items.Contains(i)||Occurs(s,i)!=1)throw new Exception("native rejection changed custody");return false;}
        if(State(i)!=old with {Section=p.Section,X=p.X,Y=p.Y}||Occurs(s,i)!=1||p.FromGrid.Items.Contains(i)||!p.IntoGrid.Items.Contains(i)||i.Section!=p.Section||i.X!=p.X||i.Y!=p.Y||!Plain(i,s.Sku))throw new Exception("native postcondition failed; stop, preserve evidence; no blind reverse");
        return true;
    }
}
