using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Numerics;
using Meitou.Data.Ui;
namespace LivingEconomyBridge.ConnectedOrder;
internal static class NativeCommercialBadge
{
    internal static bool TryAdd(List<UiControl> controls,UiControl nativeCell,int row,int shelf,int depot)
    {
        if(shelf<=0||depot<=0||(long)shelf+depot>99999||!nativeCell.Enabled||
           !nativeCell.Properties.TryGetValue("TradeItem",out var token)||
           !int.TryParse(token,NumberStyles.None,CultureInfo.InvariantCulture,out int index)||index!=row||
           !controls.Any(c=>ReferenceEquals(c,nativeCell)))return false;
        string name=nativeCell.Name+"-bridge-available";
        if(controls.Any(x=>x.Name==name))return false;
        var props=new Dictionary<string,string>{{"TextAlign","Left Top"},{"FontName","Kenshi_StandardFont_Medium"}};
        long total=(long)shelf+depot;
        controls.Add(new UiControl(name,"TextBox",nativeCell.Bounds,(shelf+"+"+depot+"="+total),"","",true,props,
            Vector4.Zero,TextColour:new(0.5f,1f,0.87f,1f),Pickable:false,TextScale:nativeCell.TextScale,Clip:nativeCell.Clip));
        return true;
    }
}