using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Numerics;
using Meitou.Data.Ui;

namespace LivingEconomyBridge.ConnectedOrder;

/// Additive controls only. Does not resize or replace the vanilla stock grid.
internal static class WarehouseCatalogControls
{
   internal const string Marker="BridgeWarehouseAction";
   internal enum Operation { Pick, Previous, Next }
   internal sealed record Intent(Operation Kind,long Epoch,long Generation,int Page,Guid RowToken);
   static bool Overlap(UiRect a,UiRect b)=>a.Width>0&&a.Height>0&&b.Width>0&&b.Height>0&&a.X<b.X+b.Width&&b.X<a.X+a.Width&&
       a.Y<b.Y+b.Height&&b.Y<a.Y+a.Height;
   static UiRect ClipTo(UiRect a,UiRect b) {
       float x=MathF.Max(a.X,b.X),y=MathF.Max(a.Y,b.Y);
       return new(x,y,MathF.Max(0,MathF.Min(a.X+a.Width,b.X+b.Width)-x),
                      MathF.Max(0,MathF.Min(a.Y+a.Height,b.Y+b.Height)-y));
   }
   static UiControl Cell(string suffix,UiRect box,UiRect clip,string text,Intent? target)
   {
       var fields=new Dictionary<string,string>{{"TextAlign","Center"},{"FontName","Kenshi_StandardFont_Medium"},
           {"NeedMouse",target is null?"false":"true"}};
       if(target is not null)fields[Marker]=string.Join("|",((int)target.Kind).ToString(CultureInfo.InvariantCulture),
         target.Epoch.ToString(CultureInfo.InvariantCulture),target.Generation.ToString(CultureInfo.InvariantCulture),
         target.Page.ToString(CultureInfo.InvariantCulture),target.RowToken.ToString("N"));
       return new("bridge-warehouses-"+suffix,"TextBox",box,text,"","",true,fields,new Vector4(.08f,.15f,.19f,.86f),
          TextColour:new(.75f,1f,.91f,1f),Pickable:target is not null,Clip:clip);
   }

   /// Caller supplies a reserved panel area from the current native layout,
   /// not a screen absolute or an item row to replace. Existing hit boxes win.
   internal static bool Append(List<UiControl> emitted,WarehouseCatalogPublisher.Frame frame,UiRect reserved,UiRect viewport,
         int requested,float rowHeight,Func<WarehouseCatalogPublisher.Row,string> rowText)
   {
       if(frame.Rows.Count==0||!float.IsFinite(rowHeight)||rowHeight is <16 or >72)return false;
       var area=ClipTo(reserved,viewport);
       if(area.Width<120||area.Height<2*rowHeight)return false;
       if(emitted.Any(c=>c.Name.StartsWith("bridge-warehouses-",StringComparison.Ordinal)||
          c.Enabled&&(c.Properties.ContainsKey("TradeItem")||c.Skin.Contains("Scroll",StringComparison.OrdinalIgnoreCase))&&
          Overlap(area,c.Clip is {} clip?ClipTo(c.Bounds,clip):c.Bounds)))return false;
       var page=WarehouseCatalogPublisher.GetPage(frame,requested,(int)(area.Height/rowHeight)-1);
       float arrow=MathF.Min(32,area.Width/5);
       string Header()=>string.Create(CultureInfo.InvariantCulture,$"Warehouse {page.Index+1}/{page.Count} ({page.Total})");
       emitted.Add(Cell("header",new(area.X+arrow,area.Y,area.Width-2*arrow,rowHeight),area,Header(),null));
       if(page.Index>0)emitted.Add(Cell("prev",new(area.X,area.Y,arrow,rowHeight),area,"<",
          new(Operation.Previous,frame.Epoch,frame.Generation,page.Index,Guid.Empty)));
       if(page.Index+1<page.Count)emitted.Add(Cell("next",new(area.X+area.Width-arrow,area.Y,arrow,rowHeight),area,">",
          new(Operation.Next,frame.Epoch,frame.Generation,page.Index,Guid.Empty)));
       for(int i=0;i<page.Rows.Count;i++){
          var row=page.Rows[i];
          emitted.Add(Cell(row.Token.ToString("N"),new(area.X,area.Y+(i+1)*rowHeight,area.Width,rowHeight),area,rowText(row),
             new(Operation.Pick,frame.Epoch,frame.Generation,page.Index,row.Token)));
       }
       return true;
   }

   internal static bool TryIntent(string screen,UiControl picked,out Intent? intent)
   {
       intent=null;
       // A stale or malformed own control is still consumed; it must not fall through
       // as an ordinary native lift or sell. Caller checks epoch/generation again.
       if(screen!="trader"||!picked.Name.StartsWith("bridge-warehouses-",StringComparison.Ordinal)||
          !picked.Properties.TryGetValue(Marker,out var code))return false;
       var a=code.Split('|');
       if(a.Length==5&&int.TryParse(a[0],NumberStyles.None,CultureInfo.InvariantCulture,out int k)&&k is 0 or 1 or 2&&
          long.TryParse(a[1],NumberStyles.None,CultureInfo.InvariantCulture,out long e)&&e>0&&
          long.TryParse(a[2],NumberStyles.None,CultureInfo.InvariantCulture,out long rev)&&rev>0&&
          int.TryParse(a[3],NumberStyles.None,CultureInfo.InvariantCulture,out int page)&&page>=0&&
          Guid.TryParseExact(a[4],"N",out var token)&&((k==0)==(token!=Guid.Empty)))
          intent=new((Operation)k,e,rev,page,token);
       return true;
   }
}
