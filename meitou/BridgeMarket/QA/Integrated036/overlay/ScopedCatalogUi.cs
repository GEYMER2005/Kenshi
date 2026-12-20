using System;
using System.Linq;
using Meitou.Data.Ui;
using Meitou.Modding;

namespace LivingEconomyBridge.Meitou;

internal static class ScopedCatalogUi
{
    internal static void Register(ModContext context,CatalogUiStatus status)
    {
        const string window="shop-catalog", title="Товары у торговца";
        string? selected=null;
        int qty=1;
        context.MeitouUi.AddUtilityPill(window,35,(_,ui,area)=>
        {
            if(status.Rows.Any(x=>x.Offer is not null) && ui.Button(window,area,title))
                context.Interface.OpenWindow(window);
        });
        context.MeitouUi.AddPanel($"mod:{context.Id}:{window}",new MeitouPanelOptions(title,Width:490,Height:335),(ctx,ui,area)=>
        {
            var rows=status.Rows;
            float s=ui.Scale,x=area.X+10*s,y=area.Y+8*s;
            UiRect Box(float dx,float dy,float width,float height)=>new(x+dx*s,y+dy*s,width*s,height*s);
            if(rows.Length==0){ui.Text("Каталог недоступен.",x,y);return;}
            if(!rows.Any(r=>r.Quote.Item==selected))selected=rows[0].Quote.Item;
            ui.Text("Товар             Прилавок / склад              Цена",x,y);
            for(int i=0;i<rows.Length;i++)
            {
                var row=rows[i];int line=24+32*i;
                if(ui.Button("catalog-sku-"+i,Box(0,line,220,25),(selected==row.Quote.Item?"● ":"")+row.Caption,disabled:row.Offer is null))
                {selected=row.Quote.Item;qty=1;}
                string stock=row.Offer is {} o?$"{o.Stock.AtCounter} / {o.Stock.AtWarehouse}":"—";
                ui.Text($"{stock}       {row.Quote.UnitPrice} cats",x+230*s,y+(line+6)*s);
            }
            var choice=rows.FirstOrDefault(r=>r.Quote.Item==selected);
            int next=30+32*rows.Length;
            if(choice is null || choice.Offer is not {} offer){ui.Text("Выберите доступный товар.",x,y+next*s);return;}
            if(ui.Button("catalog-less",Box(0,next,38,26),"-",disabled:qty<=1))--qty;
            if(ui.Button("catalog-more",Box(99,next,38,26),"+",disabled:qty>=Math.Min(1000,offer.Stock.Total)))++qty;
            if(ui.Button("catalog-all",Box(143,next,64,26),"Все",disabled:offer.Stock.Total==0))qty=(int)Math.Min(1000,offer.Stock.Total);
            ui.Text(qty.ToString(),x+49*s,y+(next+6)*s);
            int immediate=Math.Min(qty,offer.Stock.AtCounter);
            ui.Text($"Сразу: {immediate}; принесёт грузчик: {qty-immediate}",x,y+(next+43)*s);
            if(ui.Button("catalog-buy",Box(0,next+66,166,28),"Подтвердить",
                    disabled:qty<=0 || qty>offer.Stock.Total || ctx.Lead is not {IsPlayer:true}) && ctx.Lead is {IsPlayer:true} buyer)
                ctx.Enqueue(new CatalogBuyCommand(buyer.Id,qty,offer.Stock.AtCounter,offer.Stock.AtWarehouse,choice.Quote){Tick=ctx.Snapshot.Tick});
            ui.Text(string.IsNullOrEmpty(status.Note)?offer.Note:status.Note,x,y+(next+108)*s);
        });
    }
}

