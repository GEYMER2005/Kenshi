using LivingEconomyBridge.Trading;

const string Full="bandage:q1:charge100", Partial="bandage:q1:charge50";
var shelf=new OwnedLot("shelf-a","rack","bandage:q1:charge100",StockOrigin.PhysicalCounter,3,3,0);
var box=new OwnedLot("box-a","chest","bandage:q1:charge100",StockOrigin.PhysicalShopBox,10,1,1);
var depot=new OwnedLot("depot-a","warehouse","bandage:q1:charge100",StockOrigin.PhysicalWarehouse,12,4,2);
var mirror=new OwnedLot("mirror-x","shop.window","bandage:q1:charge100",StockOrigin.RenderedMirror,1000,1000,0);
void Case(bool pass,string name){if(!pass)throw new Exception(name);Console.WriteLine("PASS "+name);}
Case(NativeAvailability.TryCount(Full,[shelf,box,depot],true,out var a)&&a==new Availability(3,2,true),
     "physical 3+2 excludes customer contributions and reserves");
Case(NativeAvailability.TryCount(Full,[shelf,shelf,box,depot,mirror],true,out a)&&a==new Availability(3,2,true),
     "same physical lot and rendered mirror cannot double count");
Case(NativeAvailability.TryCount(Full,[shelf,depot],false,out a)&&a==new Availability(3,0,false),
     "unknown remote source is not confirmed zero stock and cannot reserve");
Case(NativeAvailability.TryCount(Full,[shelf,depot with{Variant=Partial}],true,out a)&&a==new Availability(3,0,true),
     "same base record with different charges cannot fill the requested row");
Case(!NativeAvailability.TryCount(Full,[shelf,shelf with{Grid="other"}],true,out _),"one lot cannot occupy two physical grids");
Case(!NativeAvailability.TryCount(Full,[shelf,shelf with{Physical=4}],true,out _),"conflicting count from one revision is untrusted");
Case(!NativeAvailability.TryCount(Full,[depot with{ConfirmedOwned=20}],true,out _),"ownership cannot exceed physical quantity");
Case(!NativeAvailability.TryCount(Full,[depot with{Reserved=5}],true,out _),"reservation cannot exceed owned share");
Case(NativeAvailability.TryCount(Full,[shelf,depot with{ConfirmedOwned=0,Reserved=0}],true,out a)&&a==new Availability(3,0,true),
     "unconfirmed deposited items occupy space but cannot be purchased");
Case(!NativeAvailability.TryCount(Full,[shelf with{Origin=(StockOrigin)42}],true,out _),"shape with unknown physical source fails closed");
