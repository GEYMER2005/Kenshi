using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using Meitou.Simulation.Items;
using Meitou.Simulation.Trading;
using LivingEconomyBridge.ConnectedOrder;
AssemblyLoadContext.Default.Resolving += (ctx,n)=> {var d=Path.Combine(args[0],n.Name+".dll");return File.Exists(d)?ctx.LoadFromAssemblyPath(d):null;};
Run();
[MethodImpl(MethodImplOptions.NoInlining)]
static void Run(){
  static ItemInstance Lot(int x,int q)=>new(){Record="583-gamedata.base", Section="main", Name="lot", X=x, Y=0, Width=1, Height=1, Quantity=q};
  static TradeItemView Row(ItemInstance a,int index)=>new(index,a.Record,a.Name,a.Section,a.X,a.Y,a.Width,a.Height,a.Quantity,a.Quality,12,12,false){
      Material=a.MaterialId,Level=a.Level, Rotated=a.Rotated, Charges=a.Charges,MaxCharges=a.MaxCharges,Company=a.CompanyId,Colour=a.ColourId,Tags=a.Tags,ModTag=a.ModTag};
  var a=Lot(0,1);var b=Lot(1,2);
  var d=Lot(0,2);
  var shop=new Shop { Terms=default }; shop.Stock.Items.AddRange([a,b]);
  var x=Row(a,0); var y=Row(b,1);
  TradeView View(params TradeItemView[] rows)=>new(default,default,"seller",100,500,5,5,rows,[],false);
  var shelf=new OfferCatalog.Source("pilot","counter",OfferCatalog.Kind.Shelf,true,true,[a,b]);
  var depot=new OfferCatalog.Source("pilot","warehouse",OfferCatalog.Kind.Depot,true,true,[d]);
  var cat=OfferCatalog.Read("pilot",[shelf,depot]);
  var badges=NativeMergedStockRows.Read(View(y,x),shop,cat);
  void Check(string label,bool ok){ if(!ok) throw new Exception(label);Console.WriteLine("PASS "+label);}
  bool Empty(TradeView w,OfferCatalog.Result c)=>NativeMergedStockRows.Read(w,shop,c).Count==0;
  Check("split 1+2 native rows yields exactly one 3+2=5 badge, lowest index despite out-of-order input",
     badges is [{Shelf:3,Depot:2} v] && v.NativeRow==x && v.NativeRow.Token.Equals(x.Token) &&
      !ReferenceEquals(v.NativeRow,x));
  Check("altered variant/material rejects partial family",Empty(View(x,y with { Material="other" }),cat));
  Check("altered existing token coordinate",!x.Token.Equals((x with { X=4 }).Token)&&Empty(View(x with { X=4 },y),cat));
  Check("altered variant quality",Empty(View(x,y with { Quality=y.Quality+1 }),cat));
  Check("wrong projected quantity",Empty(View(x,y with { Quantity=1 }),cat));
  Check("partial projection",Empty(View(y),cat));
  Check("duplicated index",Empty(View(x,y with {Index=0}),cat));
  Check("out-of-range index",Empty(View(x,y with {Index=2}),cat));
  Check("negative index",Empty(View(x,y with {Index=-1}),cat));
  var misowned=OfferCatalog.Read("pilot",[shelf,depot with {Business="other"}]);
  Check("upstream: depot classified to a foreign business is excluded (not a native owner attestation test)",misowned.Rows is [{Depot:0}] && Empty(View(x,y),misowned));
  var unattested=OfferCatalog.Read("pilot",[shelf,depot with {Attested=false}]);
  Check("upstream: unattested depot marks availability unknown",!unattested.Available && Empty(View(x,y),unattested));
  var incomplete=OfferCatalog.Read("pilot",[shelf,depot with {Complete=false}]);
  Check("upstream: incomplete depot marks availability unknown",!incomplete.Available && Empty(View(x,y),incomplete));
  Check("observational: two native items unchanged, no stock mutations", shop.Stock.Items.Count==2 && a.Quantity==1 && b.Quantity==2 && d.Quantity==2);
  Console.WriteLine("NATIVE_MERGED_ROWS_END cases=13 nativeTypes=True nativeGame=False");
}
