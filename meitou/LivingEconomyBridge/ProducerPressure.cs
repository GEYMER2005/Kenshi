using Meitou.Simulation;

namespace LivingEconomyBridge.Meitou;

internal sealed record ProducerPressure(string Site, string Input, int Target)
{
    internal bool IsValid => !string.IsNullOrWhiteSpace(Site) && Site.Length <= 256 &&
        !string.IsNullOrWhiteSpace(Input) && Input.Length <= 256 && Target > 0;

    internal decimal Factor(World world, int faction, string product)
    {
        if (faction < 0 || world.Buildings.Find(Site) is not { Complete: true } building ||
            building.Owner != faction || world.Machines.Find(Site) is not { Output: { } output } machine ||
            output.Recipe.Item != product)
            return 1m;

        long stock = 0;
        bool found = false;
        foreach (var slot in machine.Inputs)
        {
            if (!slot.Takes(Input) || slot.Rate <= 0)
                continue;

            found = true;
            stock += slot.Count;
        }

        return found ? System.Math.Max(1m, StockPricing.Factor(Target, stock)) : 1m;
    }
}
