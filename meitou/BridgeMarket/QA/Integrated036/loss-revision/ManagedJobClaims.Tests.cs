using System;
using System.IO;
using LivingEconomyBridge.Meitou;

string root=args[0];
void Test(string id,bool shouldPass,params (string Name,string Json)[] files)
{
    string dir=Path.Combine(root,id);
    Directory.CreateDirectory(dir);
    foreach(var f in files)File.WriteAllText(Path.Combine(dir,f.Name),f.Json);
    var result=ManagedJobClaims.Check(dir);
    if((result is null)!=shouldPass)throw new Exception($"{id}: result={result??"pass"}");
    Console.WriteLine($"PASS {id}: {result??"permitted"}");
}
Test("no-config",true);
Test("independent-dispatch",true,("procurement-order.json","{\"CarrierSlot\":1,\"CarrierGeneration\":0}"));
Test("distinct-roles",true,
    ("auto-haul.json","[{\"Worker\":1001}]"),
    ("procurement-order.json","{\"StableCarrier\":1002}"),
    ("qa-shop-porter.json","{\"Porter\":1003,\"Seller\":1004}"));
Test("shared-actor",false,
    ("auto-haul.json","{\"Worker\":1001}"),
    ("qa-shop-porter.json","{\"Porter\":1001,\"Seller\":1004}"));
Test("shared-seller",false,
    ("auto-haul.json","{\"Worker\":1004}"),
    ("qa-shop-porter.json","{\"Porter\":1003,\"Seller\":1004}"));
Test("ambiguous-legacy-dispatch",false,
    ("auto-haul.json","{\"Worker\":1001}"),
    ("procurement-order.json","{\"CarrierSlot\":1,\"CarrierGeneration\":0}"));
Test("two-shop-configs",false,("qa-shop-porter.json","{\"Porter\":1003}"),("qa-shop-porters.json","[]"));
