using System;
using System.Numerics;
using System.Linq;
using LebProducerDiscovery052;
using static LebProducerDiscovery052.NativeNodeSelection;
int checks=0;void Check(bool ok,string name){if(!ok)throw new Exception(name);checks++;}
Vector3 center=new(0,0,0),origin=new(0,0,15),badRaw=new(20,0,40),altRaw=new(90,0,100);
var good=new Node(3,"native-alt",altRaw,altRaw-new Vector3(0,7.44f,0),altRaw,
    true,true,true,true,true,true,true,0,true);
var bad=new Node(1,"native-selected",badRaw,null,null,true,true,false,false,false,false,false,float.NaN,false);
Selected? Test(Node alternative)=>Choose(center,badRaw,origin,[bad,alternative],true);
Check(Test(good) is {Alternative:true,OriginalIndex:1,Node.Index:3},"exact measured alternate with prospective native marker reselect");
Check(Choose(center,altRaw,origin,[bad,good],true) is {Alternative:false,Node.Index:3},"prefer original if qualified");
Check(Test(good with{NativeMarkerFromFloor=badRaw}) is null,"native prospective marker reselects different original");
Check(Test(good with{NativeMarkerFromFloor=center}) is null,"native center fallback from hypothetical floor");
Check(Choose(center,center,origin,[bad,good],true) is null,"native original center fallback forbidden");
Check(Choose(center,badRaw,origin,[],true) is null,"no authored nodes");
Check(! (Choose(center,badRaw,origin,[bad,good],false) is not null),"unverified native decoder");
Check(Test(good with{Floor=altRaw+new Vector3(0,8.01f,0)}) is null,"snap beyond prior eight");
Check(Test(good with{RawExteriorLoaded=false}) is null,"raw exterior/mesh not confirmed");
Check(Test(good with{RawWalkable=false}) is null,"unwalkable raw");
Check(Test(good with{RawOnSurface=false}) is null,"raw not native surface");
Check(Test(good with{FloorExteriorLoaded=false}) is null,"floor unloaded/interior");
Check(Test(good with{FloorWalkable=false}) is null,"floor blocked");
Check(Test(good with{FloorOnSurface=false}) is null,"floor off native surface");
Check(Test(good with{Stand=false}) is null,"no native standing point");
Check(Test(good with{StandDelta=1.01f}) is null,"stand height drift");
Check(Test(good with{DetachedNativeContact=false}) is null,"native prospective contact absent");
Check(Choose(center,badRaw,origin,[bad,good,good with{Index=4,Id="duplicate-geometry"}],true) is null,"ambiguous authored node geometry");
Check(Choose(center,badRaw,origin,[bad,good with{Index=1}],true) is null,"duplicate native index");
Check(Choose(center,badRaw,origin,[bad,good with{Id="native-selected"}],true) is null,"duplicate native ID");
Check(Choose(center,badRaw+Vector3.One,origin,[bad,good],true) is null,"unmatched native original marker");
Check(Test(good with{Floor=null}) is null,"no actual floor");
// Reproduce measured 015751732 values: original index4 exactly matched;
// one real candidate has every native geometry/contact component except origin distance.
Vector3 actualOrigin=new(56618.668f,940.36084f,-93573.12f);
Vector3 actualCenter=new(56295,978.6853f,-94085);
Vector3 node3Raw=new(56391.383f,978.6853f,-94217.375f),node3Floor=new(56391.383f,971.2429f,-94217.375f);
Vector3 node4Raw=new(56388.4f,978.6853f,-94166.55f);
var actual3=new Node(3,"StoneMineNODE004",node3Raw,node3Floor,node3Raw,true,true,true,true,true,true,true,0,true);
var actual4=new Node(4,"StoneMineNODE005",node4Raw,null,null,true,true,true,false,false,false,false,float.NaN,false);
var actual=Inspect(actualCenter,node4Raw,actualOrigin,[actual3,actual4],true);
var actualDiagnostic=actual.Candidates.Single(q=>q.Index==3);
Check(actual.OriginalIndex==4&&actual.Selected is null&&actual.GlobalReject=="no-qualified-native-node","real rejected native origin index preserved");
Check(actualDiagnostic.Flags==Reject.Origin&&MathF.Abs(actualDiagnostic.OriginDistance!.Value-683.87f)<.1f&&
      MathF.Abs(actualDiagnostic.Snap!.Value-7.442383f)<.01f,"exact measured node3 only origin cap, not geometry");
var nearIdle=new Vector3(56269.65f,981.92194f,-94055.25f);
var later=Inspect(actualCenter,node4Raw,nearIdle,[actual3,actual4],true);
Check(later.Selected is {Alternative:true,Node.Index:3}&&later.Candidates.Single(q=>q.Index==3).Flags==Reject.None,
    "only hypothetical later local natural origin qualifies same unchanged candidate");
Console.WriteLine($"PASS {checks} exact authored native alternative selection/local window controls; no actor movement or stock.");
