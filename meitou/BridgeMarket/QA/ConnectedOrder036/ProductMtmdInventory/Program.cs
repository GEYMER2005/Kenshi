using LivingEconomyBridge.ConnectedOrder;
byte[] Make(params(string,byte[])[] items){
    using var m=new MemoryStream();using var w=new BinaryWriter(m);
    w.Write("MTMD"u8);w.Write(1);w.Write(items.Length);
    foreach(var (name,value) in items){w.Write(name);w.Write(value.Length);w.Write(value);}
    return m.ToArray();
}
int cases=0;
void Check(bool ok,string name){if(!ok)throw new Exception(name);cases++;Console.WriteLine("PASS "+name);}
const string invalid="invalid-blocked";
var a=Make(("legacy",new byte[]{42}),("opaque",new byte[]{0,255}));
Check(MtmdInventory.ProductStatus(null)=="absent-unproven","absence not enrollment");
Check(MtmdInventory.ProductStatus(a)=="present-unknown-blocked","valid product container not permission");
Check(MtmdInventory.Read(a).Select(x=>x.Name).SequenceEqual(["legacy","opaque"]),"inventory names only");
Check(MtmdInventory.Section(a,"LEGACY") is null,"ordinal legacy section");
var v=MtmdInventory.Section(a,"legacy");Check(v is [42],"legacy section exact");v![0]=0;
Check(MtmdInventory.Section(a,"legacy") is [42],"detached legacy sample");
Check(MtmdInventory.ProductStatus(Make(("k",[]),("k",[])))==invalid,"duplicate keys");
Check(MtmdInventory.ProductStatus([..a,1])==invalid,"trailing bytes");
Check(MtmdInventory.ProductStatus(a[..^1])==invalid,"truncated bytes");
Check(MtmdInventory.ProductStatus(Make(("k",new byte[131073])))==invalid,"oversize section");
Check(MtmdInventory.ProductStatus(new byte[262145])==invalid,"oversize container");
Check(MtmdInventory.ProductStatus([0,..a.Skip(1)])==invalid,"wrong magic");
a[4]=9; Check(MtmdInventory.ProductStatus(a)==invalid,"wrong version");
Console.WriteLine($"PRODUCT_MTMD_INVENTORY_END cases={cases} structuralOnly=True noWriter=True");
