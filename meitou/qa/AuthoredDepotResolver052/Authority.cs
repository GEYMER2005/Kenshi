using System;
using System.Globalization;
using System.IO;
using System.Linq;

namespace LivingEconomyBridge.Qa;

/// Bindings come only from an independently approved private depot registry,
/// not a discovered same-faction container, a menu, or an offer.
internal sealed record AuthoredDepotAuthority(string Business,string Lineage,string SaveFolder,
    string TownInstance,string TownRecord,string Owner,string Zone,string Parent,string ParentRecord,
    string InteriorLayout,int ChildOrdinal,string FixtureRecord,float ParentX,float ParentZ,int Width,int Height)
{
    internal string ParentKey=>Zone+":"+Parent;
    internal string FixtureKey=>ParentKey+"/"+ChildOrdinal.ToString(CultureInfo.InvariantCulture);
    internal string BareFixtureKey=>Parent+"/"+ChildOrdinal.ToString(CultureInfo.InvariantCulture);
    internal string ContainerKey=>"meitou container "+ChildOrdinal.ToString(CultureInfo.InvariantCulture);
    internal (string Kind,AuthoredDepotAuthority Binding,string FixtureKey) Identity
        =>("authored-private-fixture",this,FixtureKey);
    internal bool ParentAlias(string? key)=>key==Parent||key==ParentKey;
    internal bool FixtureAlias(string? key)=>key==FixtureKey||key==BareFixtureKey;

    static bool Token(string? s)=>s is {Length:>0 and <=180} &&
        s.All(c=>char.IsAsciiLetterOrDigit(c)||c is '-' or '_' or '.');
    static bool Layout(string? s)=>s is {Length:>0 and <=180}&&s.Trim()==s&&!s.Any(char.IsControl);
    static bool ZoneToken(string z)
    {
        if(z?.Split('.') is not [var x,var y]||!Parse(x,out int a)||!Parse(y,out int b))return false;
        return z==FormattableString.Invariant($"{a}.{b}");
        static bool Parse(string s,out int x)=>int.TryParse(s,NumberStyles.AllowLeadingSign,CultureInfo.InvariantCulture,out x);
    }
    internal bool Valid=>Token(Business)&&Token(Lineage)&&SaveFolder is {Length:>0 and <=1024}&&
        Path.IsPathFullyQualified(SaveFolder)&&Token(TownInstance)&&Token(TownRecord)&&Token(Owner)&&
        ZoneToken(Zone)&&Token(Parent)&&Token(ParentRecord)&&Layout(InteriorLayout)&&
        ChildOrdinal is >=0 and <=255&&Token(FixtureRecord)&&float.IsFinite(ParentX)&&float.IsFinite(ParentZ)&&
        Width is >0 and <=128&&Height is >0 and <=128;
    internal bool Bound(string business,string lineage,string? liveSave)=>
        Valid&&business==Business&&lineage==Lineage&&string.Equals(SaveFolder,liveSave,
          OperatingSystem.IsWindows()?StringComparison.OrdinalIgnoreCase:StringComparison.Ordinal);
}

[Flags]
internal enum DepotRejection
{
    None=0, Authority=1, Town=2, Parent=4, Zone=8, Declaration=16, LiveFixture=32,
    Geometry=64, HomeAlias=128, ShopAlias=256, OtherFixture=512, MachineAlias=1024
}
