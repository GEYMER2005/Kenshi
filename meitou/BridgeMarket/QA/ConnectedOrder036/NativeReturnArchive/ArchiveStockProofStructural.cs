using System;
using P=LivingEconomyBridge.ConnectedOrder.NativeArchiveStockProof;
var key=new P.Warehouse("authorized-lineage","exact-native-site","native-storage","faction",2);
var steel=new P.Lot("steel","sku=steel;material=steel;meta=x","backpack_content",2);
var cotton=new P.Lot("cloth","sku=cloth;material=fabric;meta=x","backpack_content",3);
var archive=new P.Prior(key,1,true,[steel,cotton]);
var activeEmpty=new P.Live(key,true,true,true,false,false,[]);
int pass=0;
void Check(bool ok,string name){if(!ok)throw new InvalidOperationException(name);pass++;Console.WriteLine("CLOUD_ARCHIVE_CASE "+name);}
Check(P.Preview(key,archive,activeEmpty,[cotton with{Units=1},steel,cotton with{Units=2}])==P.Result.ExactArchive,
    "same exact variants even if native stacks regroup");
Check(P.Preview(key,archive,activeEmpty,[steel with{ExactVariant="same-id-other-metadata"},cotton])==P.Result.DryRunMismatch,
    "same SKU not same variant");
Check(P.Preview(key,archive,activeEmpty,[steel with{Units=3},cotton with{Units=2}])==P.Result.DryRunMismatch,
    "same total cannot compensate wrong lots");
Check(P.Preview(key,archive,activeEmpty with{Binding=key with{ExactSite="neighbor"}},[steel,cotton])==P.Result.Unattested,
    "same owner wrong site");
Check(P.Preview(key,archive with{NativeInventoryRecords=2},activeEmpty,[steel,cotton])==P.Result.Unattested,
    "ambiguous source rejected");
Check(P.Preview(key,archive with{NativeOwnerConfirmed=false},activeEmpty,[steel,cotton])==P.Result.Unattested,
    "unknown native owner rejected");
Check(P.Preview(key,archive,activeEmpty with{ExactMachine=false},[steel,cotton])==P.Result.NotReady,"unknown machine not zero");
Check(P.Preview(key,archive,activeEmpty with{NativeShop=true},[steel,cotton])==P.Result.NotReady,"shop mirror not a depot");
Check(P.Preview(key,archive,activeEmpty with{IsProducer=true},[steel,cotton])==P.Result.NotReady,"producer not a plain depot");
Check(P.Preview(key,archive,activeEmpty with{Existing=[steel]},[steel,cotton])==P.Result.NonEmpty,"never top up active live stock");
Check(P.Preview(key,archive with{SavedRows=[]},activeEmpty,[])==P.Result.EmptySaved,"empty archive yields no goods");
Check(P.Preview(key,archive,activeEmpty,[steel with{Section="floor"},cotton])==P.Result.DryRunMismatch,"invalid storage subsection");
Console.WriteLine($"CLOUD_ARCHIVE_PROOF_END pass=True cases={pass} structuralOnly=True");
