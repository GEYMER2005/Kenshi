using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using Meitou.Simulation;
using Meitou.Simulation.Items;
using Meitou.Simulation.Trading;

namespace BridgeMarket.QA;

internal static class NativeGeometryQa
{
    const BindingFlags Any=BindingFlags.Instance|BindingFlags.Static|BindingFlags.Public|BindingFlags.NonPublic;
    static readonly MethodInfo? MainClosed=typeof(InventoryCommands).GetMethod("MainClosed",Any,null,[typeof(CharacterCold)],null);
    record Cell(ItemInstance Ref,string Record,string Section,int X,int Y,int W,int H);
    record Grid(Inventory Ref,object List,int W,int H,Cell[] Cells);
    static bool Clean(Type t,params string[] names)
    {
        var methods=t.GetMethods(Any).Concat(t.GetNestedTypes(Any).SelectMany(x=>x.GetMethods(Any))).ToArray();
        return names.All(name=>methods.Any(x=>x.Name==name)&&methods.Where(x=>x.Name==name).All(x=>Harmony.GetPatchInfo(x) is null));
    }
    static bool Read(Inventory g,string section,ItemInstance lot,HashSet<object> identities,out Grid? result,out string reason)
    {
        result=null;reason="grid-topology";
        if(g.GetType()!=typeof(Inventory)||!identities.Add(g)||!identities.Add(g.Items)||
           g.Items.Count>512||g.Width is <1 or >128||g.Height is <1 or >128||
           lot.Width>g.Width||lot.Height>g.Height)return false;
        var cells=new List<Cell>();
        var tiles=new bool[g.Width,g.Height];
        foreach(var x in g.Items)
        {
            reason="item-type-or-alias";
            if(x is null||x.GetType()!=typeof(ItemInstance)||!identities.Add(x)||string.IsNullOrEmpty(x.Record)||string.IsNullOrEmpty(x.Section))return false;
            reason="existing-buyer-family";
            if(x.Record==lot.Record)return false;
            if(x.Section!=section)continue;
            reason="active-grid-stolen-or-locked";
            if(x.Lock is not null||x.IsLocked||x.Mark!=StolenMark.None)return false;
            reason="active-grid-geometry";
            if(x.WidInvalid(g)||x.Quantity<1)return false;
            for(int j=x.Y;j<x.Y+x.Height;j++)for(int i=x.X;i<x.X+x.Width;i++)
            { if(tiles[i,j])return false;tiles[i,j]=true; }
            cells.Add(new(x,x.Record,x.Section,x.X,x.Y,x.Width,x.Height));
        }
        result=new(g,g.Items,g.Width,g.Height,cells.ToArray());
        reason="ok";return true;
    }
    static bool WidInvalid(this ItemInstance x,Inventory g)=>
        x.Width is <1 or >128||x.Height is <1 or >128||x.X<0||x.Y<0||x.X>g.Width-x.Width||x.Y>g.Height-x.Height;
    static bool Open(Grid g,int width,int height)
    {
        for(int y=0;y<=g.H-height;y++)for(int x=0;x<=g.W-width;x++)
            if(!g.Cells.Any(c=>x<c.X+c.W&&c.X<x+width&&y<c.Y+c.H&&c.Y<y+height))return true;
        return false;
    }
    static bool Same(Grid? a,Grid? b)=>a is null?b is null:b is not null&&
        ReferenceEquals(a.Ref,b.Ref)&&ReferenceEquals(a.List,b.List)&&a.W==b.W&&a.H==b.H&&
        a.Cells.Length==b.Cells.Length&&a.Cells.Zip(b.Cells).All(x=>ReferenceEquals(x.First.Ref,x.Second.Ref)&&x.First==x.Second);

    internal static void Observe(CharacterCold buyer,ItemInstance lot,Inventory stock,IReadOnlyList<Inventory> shelves,long tick,Func<bool> mounted,Action<string> log)
    {
        void Unknown(string cause)=>log($"QA_A_NATIVE_GEOMETRY_UNKNOWN tick={tick} reason={cause} fit=unknown noCopy=True noPlacement=True noBuy=True");
        try{
            if(buyer.Inventory is not {} bag||lot.GetType()!=typeof(ItemInstance)||lot.Quantity!=1||lot.Width is <1 or >128||lot.Height is <1 or >128||
               lot.Contents is not null||lot.Lock is not null||lot.IsLocked||lot.Mark!=StolenMark.None||lot.Unique||lot.Death||
               MainClosed is null||Harmony.GetPatchInfo(MainClosed) is not null||
               !Clean(typeof(Inventory),"HasRoomIn","Room","FindCell","BlockedTo","LimitOf","SameStack","get_Items","get_Width","get_Height","get_Limited","get_StackBonusMinimum","get_StackBonusMult")||
               !Clean(typeof(ItemInstance),"get_Record","get_Section","get_X","get_Y","get_Width","get_Height","get_Rotated","get_Mark","get_Quantity","get_StackLimit","get_Type","get_Contents","get_Lock","get_IsLocked")||
               !Clean(typeof(InventoryCommands),"NeverStacks")||!Clean(typeof(ItemInfo),"StackLimitIn")||
               !Clean(typeof(StolenMark),"op_Equality","op_Inequality","Equals","get_Robbed","get_Faction")||
               !Clean(typeof(CharacterCold),"get_Inventory","get_IsPlayer","get_Medical","get_Fighter","get_Appearance")||
               typeof(World).GetProperty("Squads",Any) is not {} registry||!Clean(registry.PropertyType,"IsAnimal")||
               !Clean(typeof(TradeSystem),"PutBought","PutRest","Place","IntoWornBag")||
               !Clean(typeof(Inventory),"Add","AddTo","TopUp","Place","get_Backpack","<get_Backpack>b__16_0")||
               MainClosed.Invoke(null,[buyer]) is not bool closed){Unknown("leaf-or-plain-item-unverified");return;}
            var admitted=new HashSet<object>(ReferenceEqualityComparer.Instance);
            foreach(var g in shelves.Prepend(stock))
            {
                if(g.GetType()!=typeof(Inventory)||!admitted.Add(g)||!admitted.Add(g.Items)||g.Items.Count>4096)
                {Unknown("seller-topology-unverified");return;}
                foreach(var i in g.Items) if(i is null||!admitted.Add(i)){Unknown("seller-item-alias");return;}
            }
            if(!stock.Items.Any(x=>ReferenceEquals(x,lot))||!mounted()){Unknown("native-source-moved");return;}
            bool Capture(out Grid? main,out Grid? worn,out ItemInstance? wearer,out string reason)
            {
                main=worn=null;wearer=null;
                var all=new HashSet<object>(admitted,ReferenceEqualityComparer.Instance);
                if(!Read(bag,"main",lot,all,out main,out reason))return false;
                var candidates=bag.Items.Where(x=>x.Section=="backpack_attach").Take(2).ToArray();
                if(candidates.Length>1){reason="multiple-worn-packs";return false;}
                if(candidates.Length==0)return true;
                wearer=candidates[0];
                if(wearer.Lock is not null||wearer.IsLocked||wearer.Mark!=StolenMark.None||wearer.Contents is not {} content)
                {reason="worn-pack-policy";return false;}
                return Read(content,"backpack_content",lot,all,out worn,out reason);
            }
            if(!Capture(out var m,out var b,out var pack,out string fail)||m is null){Unknown(fail);return;}
            int width=lot.Width,height=lot.Height;
            bool main=!closed&&m.Ref.HasRoomIn("main",lot),worn=b is not null&&b.Ref.HasRoomIn("backpack_content",lot);
            if(main!=(!closed&&Open(m,width,height))||worn!=(b is not null&&Open(b,width,height)))
            {Unknown("native-vs-independent-geometry");return;}
            if(!mounted()||!ReferenceEquals(buyer.Inventory,bag)||MainClosed.Invoke(null,[buyer]) is not bool currentClosed||closed!=currentClosed||
               lot.Width!=width||lot.Height!=height||lot.Quantity!=1||lot.Mark!=StolenMark.None||lot.Lock is not null||lot.IsLocked||
               !Capture(out var mm,out var bb,out var pp,out _)||!ReferenceEquals(pack,pp)||!Same(m,mm)||!Same(b,bb))
            {Unknown("scope-or-geometry-changed");return;}
            log($"QA_A_NATIVE_GEOMETRY_CERT tick={tick} requested=1 sectionMain=main sectionWorn=backpack_content mainClosed={closed} mainRoom={main} wornPresent={b is not null} wornRoom={worn} noRoomPrediction={!main&&!worn} noSameRecord=True physicalGeometryMatched=True noCopy=True noPlacement=True noBuy=True");
        }catch(Exception e){Unknown(e.GetBaseException().GetType().Name);}
    }
}
