using System;
using System.IO;
using LivingEconomyBridge.Qa;

var save=Path.GetFullPath("test-save");
var a=new AuthoredDepotAuthority("bus","line",save,"1-town-INGAME","town-record","faction-id","43.11",
    "84-parent-INGAME","authored-model","Exact Private Interior",0,"fixture-model",53500,-94800,8,6);
static void Assert(bool actual,string name)
{
    if(!actual)throw new InvalidOperationException(name);
}
Assert(a.Bound("bus","line",save),"exact private authority");
Assert(!a.Bound("other","line",save)&&!a.Bound("bus","other",save)&&!a.Bound("bus","line",null)&&
    !a.Bound("bus","line",Path.GetFullPath("other-save")),"untrusted scope refused");
Assert(a.ParentKey=="43.11:84-parent-INGAME"&&a.FixtureKey=="43.11:84-parent-INGAME/0"&&
    a.ContainerKey=="meitou container 0","deterministic keys");
Assert(a.ParentAlias(a.Parent)&&a.ParentAlias(a.ParentKey)&&a.FixtureAlias(a.BareFixtureKey)&&
    a.FixtureAlias(a.FixtureKey),"only exact authored aliases");
foreach(var bad in new[]{null,"","43.12:84-parent-INGAME","43.11:84-parent-INGAME/0","84-PARENT-INGAME",
    "townwork:43.11:84-parent-INGAME","84-parent-INGAME-extra","shop","platform","84-parent-INGAME/00"})
    Assert(!a.ParentAlias(bad),"no parent fallback");
foreach(var bad in new[]{null,"","43.12:84-parent-INGAME/0","43.11:84-parent-INGAME","84-parent-INGAME/1",
    "townwork:43.11:84-parent-INGAME/0","84-parent-INGAME/00","84-PARENT-INGAME/0"})
    Assert(!a.FixtureAlias(bad),"no fixture fallback");
foreach(var denied in new[]{a with{Zone="043.11"},a with{Zone="43.11:other"},a with{Zone="+43.11"},
    a with{Parent="43.11:84-parent-INGAME"},a with{Parent="../parent"},a with{ParentRecord=""},a with{Width=0},
    a with{Height=-1},a with{ParentX=float.NaN},a with{ParentZ=float.PositiveInfinity},
    a with{SaveFolder="relative"},a with{ChildOrdinal=-1},a with{ChildOrdinal=256},
    a with{InteriorLayout=" layout "},a with{InteriorLayout="line\nlayout"}})
    Assert(!denied.Valid,"malformed authority refused");
foreach(var changed in new[]{a with{Owner="other-faction"},a with{FixtureRecord="other-record"},a with{TownInstance="other-town"},
    a with{TownRecord="other-model"},a with{InteriorLayout="Other Layout"},a with{ChildOrdinal=1},a with{Width=9},
    a with{ParentX=53501},a with{SaveFolder=Path.GetFullPath("other-save")}})
    Assert(a.Identity!=changed.Identity,"no authority alias across changed binding");
Console.WriteLine("PASS: exact authority, canonical identity, and deny cases (pure tests; no native live witness).");
