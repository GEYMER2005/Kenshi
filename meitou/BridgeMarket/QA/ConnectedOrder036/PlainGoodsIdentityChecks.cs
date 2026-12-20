using System;
using System.IO;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using Meitou.Simulation.Items;
using LivingEconomyBridge.ConnectedOrder;
AssemblyLoadContext.Default.Resolving += (ctx,n)=> {var d=Path.Combine(args[0],n.Name+".dll");return File.Exists(d)?ctx.LoadFromAssemblyPath(d):null;};
Run();
[MethodImpl(MethodImplOptions.NoInlining)]
static void Run(){
 static void P(string label,bool condition){if(!condition)throw new InvalidOperationException(label); Console.WriteLine("PASS "+label);}
 static ItemInstance I(string id)=>new ItemInstance{Record=id,Name="Same display title",Quantity=1,Width=1,Height=1};
 var a=I("raw-native");var b=I("raw-native");
 P("identical native ordinary rows comparable",PlainGoodsIdentity.CanCompare(a,b));
 P("localized title collisions stay distinct",!PlainGoodsIdentity.CanCompare(a,I("another-mod-record")));
 b.Charges=3;P("charged variant stays distinct",!PlainGoodsIdentity.CanCompare(a,b));
 b.Charges=a.Charges;b.SetTag("some.mod","distinct");P("external ownership mark stays distinct",!PlainGoodsIdentity.CanCompare(a,b));
 b=I("raw-native");b.Unique=true;P("individual items not coalesced",!PlainGoodsIdentity.CanCompare(a,b));
 b=I("raw-native");b.Quality=float.NaN;P("invalid physical data not coalesced",!PlainGoodsIdentity.CanCompare(a,b));
 b=I("raw-native");b.CompanyId="other";P("different native manufacturer stays distinct",!PlainGoodsIdentity.CanCompare(a,b));
}
