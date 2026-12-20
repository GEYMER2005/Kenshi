using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using LivingEconomyBridge.Market;

if (args.Length != 1) throw new ArgumentException("Supply an isolated fixtures directory");
var root = Path.GetFullPath(args[0]);
var a = Path.Combine(root, "saves", "Bridge-QA-A");
var b = Path.Combine(root, "saves", "Bridge-QA-B");
var single = "native-depot-load.json";
var plural = args.Length == 1 ? Environment.GetEnvironmentVariable("BRIDGE_TEST_DEPOT_MULTI") ?? "native-depot-loads.json" : "";
DepotScope S(string path, string site="site-A", string item="sku-A") =>
    new(path,site,"building","faction",23,item);
string J<T>(T value) => JsonSerializer.Serialize(value);
string Fixture(string name,string? one=null,string? many=null) {
    var p=Path.Combine(root,name);
    if(Directory.Exists(p)) throw new IOException("Fixture directory already exists: "+p);
    Directory.CreateDirectory(p);
    if(one!=null) File.WriteAllText(Path.Combine(p,single),one);
    if(many!=null) File.WriteAllText(Path.Combine(p,plural),many);
    return p;
}
void Check(bool ok,string name) {
    if(!ok) throw new Exception("FAIL "+name);
    Console.WriteLine("PASS "+name);
}
void Reject(string name,string? one=null,string? many=null) {
    var p=Fixture(name,one,many);
    try { _=DepotScope.ReadConfigs(p); }
    catch(InvalidDataException) { Check(true,name); return; }
    throw new Exception("FAIL expected InvalidDataException: "+name);
}
DepotScope[] Read(string name,string? one=null,string? many=null) =>
    DepotScope.ReadConfigs(Fixture(name,one,many));
Check(Read("missing").Length==0,"missing");
Check(Read("legacy-single",J(S(a))).Single().SaveFolder==a,"legacy-single");
Check(Read("positive-disjoint-site",null,J(new[]{S(a),S(a,"site-B")})).Length==2,"positive-disjoint-site");
Check(Read("positive-disjoint-save",null,J(new[]{S(a),S(b)})).Length==2,"positive-disjoint-save");
Check(Read("positive-16",null,J(Enumerable.Range(0,16).Select(i=>S(a,"site-"+i)).ToArray())).Length==16,"positive-16");
Reject("zero",null,"[]");
Reject("one",null,J(new[]{S(a)}));
Reject("seventeen",null,J(Enumerable.Range(0,17).Select(i=>S(a,"site-"+i)).ToArray()));
Reject("two-inputs",J(S(a)),J(new[]{S(a,"site-C"),S(b)}));
Reject("dup-different-sku",null,J(new[]{S(a),S(a,item:"sku-B")}));
Reject("dup-trailing-separator",null,J(new[]{S(a),S(a+Path.DirectorySeparatorChar,item:"sku-B")}));
Reject("dup-dot-segment",null,J(new[]{S(a),S(Path.Combine(a,".","child",".."),item:"sku-B")}));
if(OperatingSystem.IsWindows()) Reject("dup-windows-case",null,J(new[]{S(a),S(a.ToUpperInvariant(),item:"sku-B")}));
Reject("relative-save",null,J(new[]{S(a),S("relative","site-B")}));

var scoped=Read("mixed-scope",J(S(a) with{AdditionalItems=["sku-B","sku-C"]})).Single();
Check(scoped.Accepts("sku-A")&&scoped.Accepts("sku-B")&&scoped.Accepts("sku-C"),"mixed declared records only");
Check(!scoped.Accepts("SKU-B")&&!scoped.Accepts("sku-D"),"ordinarily exact SKU identity");
Reject("mixed-repeated-primary",J(S(a) with{AdditionalItems=["sku-A"]}));
Reject("mixed-repeated-secondary",J(S(a) with{AdditionalItems=["sku-B","sku-B"]}));
Reject("mixed-empty",J(S(a) with{AdditionalItems=[]}));
Reject("mixed-too-many",J(S(a) with{AdditionalItems=["b","c","d","e"]}));
Reject("mixed-blank",J(S(a) with{AdditionalItems=[" "]}));
Reject("mixed-false-alias",J(S(a) with{AdditionalItems=["sku-B "]}));
Reject("mixed-null",J(S(a) with{AdditionalItems=[null!]}));
Reject("mixed-duplicate-site",null,J(new[]{S(a) with{AdditionalItems=["sku-B"]},S(a,item:"sku-C")}));
