using System;
using System.Linq;
using Meitou.Simulation;
using Meitou.Simulation.Trading;

namespace LivingEconomyBridge.Meitou;

internal sealed class ShopRestockAudit(int squad, string? building, Action<string> log) : ITickSystem
{
    private Shop? previousShop;
    private int previousFills;

    public void SlowWorld(World world)
    {
        if (world.Tick % 30 != 0)
            return;

        var shop = building is null
            ? world.Squads.Find(squad)?.Shop
            : world.Squads.All.Select(entry => entry.Shop).FirstOrDefault(candidate => candidate?.Building == building);
        if (!ReferenceEquals(previousShop, shop))
        {
            previousShop = shop;
            previousFills = shop?.Fills ?? 0;
            return;
        }

        if (shop is null)
            return;

        int fills = shop.Fills;
        if (fills > previousFills)
            log($"Native stock fill: shop {building ?? squad.ToString()}; tick {world.Tick}; fill {previousFills} -> {fills}.");
        previousFills = fills;
    }
}
