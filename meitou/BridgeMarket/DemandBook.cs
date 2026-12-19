using System;
using System.Collections.Generic;

namespace LivingEconomyBridge.Market;

/// A simulator ledger, not registered with Meitou. Only explicit, uniquely identified receipts can commit.
/// A rejected/duplicate delivery or return makes no changes. The bounded log fails closed, never evicts IDs.
public sealed class DemandBook(Policy policy, int maxEvents = 4096)
{
    sealed record Delivery(string Id, Listing Listing, Category Rule, int Units);
    readonly List<Delivery> deliveries = new();
    readonly Dictionary<string, int> remaining = new(StringComparer.Ordinal);
    readonly Dictionary<(Shop, string), ItemState> items = new();
    readonly Dictionary<(Shop, string), CategoryState> categories = new();
    readonly Dictionary<string, WorldState> worlds = new(StringComparer.Ordinal);
    readonly HashSet<string> eventIds = new(StringComparer.Ordinal);
    int lastDay;

    string Key(Listing listing, Category rule) => rule.Shared ? "category:" + rule.Name : "item:" + listing.Item?.Id;
    Sample Read(Listing listing, Category? rule)
    {
        if (listing.Shop is not { } shop || rule is null) return default;
        return new(items.GetValueOrDefault((shop, Key(listing, rule))), categories.GetValueOrDefault((shop, rule.Name)),
            worlds.GetValueOrDefault(rule.Name));
    }
    public Offer Preview(Listing q, Category? rule) => DemandModel.Quote(q, rule, policy, Read(q, rule));
    public int EventCount => eventIds.Count;

    public bool Delivered(string eventId, Listing listing, Category rule, int actualUnits)
    {
        if (!NewEvent(eventId, listing.Day) || actualUnits < 1 || actualUnits > listing.Units
            || !CanRecord(listing, rule)) return false;
        var delivery = new Delivery(eventId, listing, rule, actualUnits);
        Update(delivery, actualUnits);
        deliveries.Add(delivery);
        remaining.Add(eventId, actualUnits);
        eventIds.Add(eventId);
        lastDay = listing.Day;
        return true;
    }

    public bool Returned(string eventId, string originalId, Shop atShop, string itemId, int returnedUnits, int day)
    {
        if (!NewEvent(eventId, day) || returnedUnits < 1 ||
            !remaining.TryGetValue(originalId, out var units) || returnedUnits > units)
            return false;
        int n = deliveries.FindIndex(x => x.Id == originalId);
        var original = deliveries[n];
        // Candidate same-day buyback only. No event ID or object lineage should be guessed from a tick.
        if (original.Listing.Shop != atShop || original.Listing.Item?.Id != itemId || original.Listing.Day != day)
            return false;
        remaining[originalId] = units - returnedUnits;
        items.Clear(); categories.Clear(); worlds.Clear();
        foreach (var delivery in deliveries)
        {
            int effective = remaining[delivery.Id];
            if (effective != 0) Update(delivery, effective);
        }
        eventIds.Add(eventId);
        lastDay = day;
        return true;
    }

    bool NewEvent(string id, int day) =>
        !string.IsNullOrWhiteSpace(id) && id.Length <= 200 && day >= lastDay &&
        eventIds.Count < Math.Clamp(maxEvents, 1, 24_000) && !eventIds.Contains(id);

    Offer Inspect(Listing listing, Category rule) =>
        DemandModel.Quote(listing with { BuyerBudget = 0 }, rule, policy, Read(listing, rule));
    bool CanRecord(Listing listing, Category rule) =>
        Inspect(listing, rule).Decision == Decision.NoCapacity;

    void Update(Delivery delivery, int units)
    {
        var q = delivery.Listing;
        var c = delivery.Rule;
        var next = DemandModel.RecordDelivered(Inspect(q, c), q, c, policy, units);
        var shop = q.Shop!.Value;
        items[(shop, Key(q, c))] = next.Item;
        categories[(shop, c.Name)] = next.Category;
        worlds[c.Name] = next.World;
    }
}
