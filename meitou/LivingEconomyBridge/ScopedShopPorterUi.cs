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
        // In Meitou 0.33, AddPanel registers the literal ID, but OpenWindow prefixes it.
        context.MeitouUi.AddPanel($"mod:{context.Id}:{window}", new MeitouPanelOptions(name, Width: 390, Height: settings.PickupSite is null ? 214 : 246), (ctx, ui, area) =>
        {
            float scale = ui.Scale;
            float x = area.X + 10 * scale, y = area.Y + 8 * scale;
            UiRect ButtonAt(float dx, float dy, float width, float height) =>
                new(x + dx * scale, y + dy * scale, width * scale, height * scale);
            var offer = status.Offer;
            if (offer is null) { ui.Text("Магазин недоступен", x, y); return; }
            var stock = offer.Stock;
            ui.Text($"Сейчас: {stock.AtCounter}    Со склада: {stock.AtWarehouse}", x, y);
            ui.Text($"Цена: {settings.UnitPrice} катов за единицу", x, y + 23 * scale);
            if (ui.Button("less", ButtonAt(0, 48, 34, 26), "-", disabled: units <= 1)) --units;
            if (ui.Button("more", ButtonAt(95, 48, 34, 26), "+", disabled: units >= Math.Min(1000, stock.Total))) ++units;
            if (ui.Button("all", ButtonAt(135, 48, 61, 26), "Все", disabled: stock.Total == 0)) units = (int)Math.Min(1000, stock.Total);
            ui.Text(units.ToString(), x + 47 * scale, y + 55 * scale);
            int now = Math.Min(stock.AtCounter, units);
            ui.Text($"К выдаче: {now} сейчас, {units - now} принесёт грузчик", x, y + 85 * scale);
            if (ui.Button("confirm", ButtonAt(0, 110, 150, 26), "Подтвердить",
                    disabled: units > stock.Total || ctx.Lead is not { IsPlayer: true }) && ctx.Lead is { IsPlayer: true } buyer)
                ctx.Enqueue(new PorterOrderCommand(buyer.Id, units, stock.AtCounter, stock.AtWarehouse, offer.Revision, settings.CounterSite) { Tick = ctx.Snapshot.Tick });
            ui.Text(offer.Note, x, y + 147 * scale);
            if (ctx.Lead is { IsPlayer: true } claimant && offer.Waiting?.TryGetValue(claimant.Id, out var ready) == true &&
                ui.Button("claim", ButtonAt(0, 168, 205, 26), $"Забрать из ящика: {ready.AtPickup}"))
                ctx.Enqueue(new PorterClaimCommand(claimant.Id, ready.Id, settings.CounterSite) { Tick = ctx.Snapshot.Tick });
        });
    }
}
