using System;
using System.Collections.Generic;
using Meitou.Data.Ui;
using Meitou.Modding;
using Meitou.Simulation;

namespace LivingEconomyBridge.Meitou;

internal sealed record PorterOrderCommand(CharacterId Buyer, int Quantity, int AtCounter, int AtWarehouse, long Quote, string Counter) : SimCommand;
internal sealed record PorterClaimCommand(CharacterId Buyer, long OrderId, string Counter) : SimCommand;
internal sealed record PorterOffer(ShelfAvailability Stock, long Revision, string Note,
    IReadOnlyDictionary<CharacterId, ShelfOrderView>? Waiting = null);

internal static class ScopedShopPorterUi
{
    internal static void Register(ModContext context, ShopPorterSettings settings, ShopPorterStatus status, string suffix, int? number)
    {
        string window = $"porter-{suffix}";
        string name = number is int i ? $"Заказ: магазин {i}" : "Заказ у торговца";
        int units = 1;
        context.MeitouUi.AddUtilityPill(window, 35, (_, ui, area) =>
        {
            if (status.Offer is not null && ui.Button(window, area, name))
                context.Interface.OpenWindow(window);
        });
        context.MeitouUi.AddPanel(window, new MeitouPanelOptions(name, Width: 390, Height: settings.PickupSite is null ? 192 : 222), (ctx, ui, area) =>
        {
            float x = area.X + 10, y = area.Y + 8;
            var offer = status.Offer;
            if (offer is null) { ui.Text("Магазин недоступен", x, y); return; }
            var stock = offer.Stock;
            ui.Text($"Сейчас: {stock.AtCounter}    Со склада: {stock.AtWarehouse}", x, y);
            ui.Text($"Цена: {settings.UnitPrice} катов за единицу", x, y + 23);
            if (ui.Button("less", new UiRect(x, y + 48, 34, 26), "-", disabled: units <= 1)) --units;
            if (ui.Button("more", new UiRect(x + 95, y + 48, 34, 26), "+", disabled: units >= Math.Min(1000, stock.Total))) ++units;
            if (ui.Button("all", new UiRect(x + 135, y + 48, 61, 26), "Все", disabled: stock.Total == 0)) units = (int)Math.Min(1000, stock.Total);
            ui.Text(units.ToString(), x + 47, y + 55);
            int now = Math.Min(stock.AtCounter, units);
            ui.Text($"К выдаче: {now} сейчас, {units - now} принесёт грузчик", x, y + 85);
            if (ui.Button("confirm", new UiRect(x, y + 110, 150, 26), "Подтвердить",
                    disabled: units > stock.Total || ctx.Lead is not { IsPlayer: true }) && ctx.Lead is { IsPlayer: true } buyer)
                ctx.Enqueue(new PorterOrderCommand(buyer.Id, units, stock.AtCounter, stock.AtWarehouse, offer.Revision, settings.CounterSite) { Tick = ctx.Snapshot.Tick });
            ui.Text(offer.Note, x, y + 147);
            if (ctx.Lead is { IsPlayer: true } claimant && offer.Waiting?.TryGetValue(claimant.Id, out var ready) == true &&
                ui.Button("claim", new UiRect(x, y + 168, 205, 26), $"Забрать из ящика: {ready.AtPickup}"))
                ctx.Enqueue(new PorterClaimCommand(claimant.Id, ready.Id, settings.CounterSite) { Tick = ctx.Snapshot.Tick });
        });
    }
}
