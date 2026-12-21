using B = LivingEconomyBridge.ConnectedOrder.BusinessCustodyEnvelope;
using C = LivingEconomyBridge.ConnectedOrder.CarriedCheckoutEnvelope;
using G = LivingEconomyBridge.ConnectedOrder.SharedPhysicalAdmission;

var a = new B.Binding("shop-A", "counter-A", "faction-1", "depot-1", 21);
var b = new B.Binding("shop-B", "counter-B", "faction-1", "depot-1", 31);
var x = new B.Binding("shop-X", "counter-X", "faction-1", "depot-X", 41);
var scope = new B.Scope("m04-shared-structural-only", 11, [a, b, x]);
var empty = new B.Snapshot(1, scope.Lineage, scope.Buyer, 0, []);
var grid = new object();
var other = new object();
var live = new G.Binding(a.Owner, a.Depot, grid);
var otherLive = new G.Binding(x.Owner, x.Depot, other);
G.Binding[] bindings = [live, otherLive];
var stock = new G.Observation(scope.Lineage, 0, 110, a.Owner, a.Depot, "goods", "variant-1", grid, 3);

static Guid Id(int n) => new(n, 0, 0, new byte[8]);
B.Row Order(B.Binding binding, int n, int units, string variant = "variant-1") =>
    new(new(Id(n), scope.Lineage, binding.Business, binding.Counter, binding.Owner, binding.Seller,
        scope.Buyer, "quote-v1", "goods", variant, units, 30),
        (ulong)(70 + n), binding.Depot, Id(100 + n), 100, 300, B.Stage.Accepted, null);
var aOrder = Order(a, 1, 2);
var bOrder = Order(b, 2, 2);
var count = 0;
void Check(G.Outcome expected, G.Outcome result, string title)
{
    if (expected != result) throw new InvalidOperationException(title + ": " + result);
    count++;
}
G.Outcome Test(B.Snapshot j, B.Row order, G.Observation observed, G.Binding? binding = null,
    G.Binding[]? all = null, long now = 110) => G.Inspect(scope, j, order, observed, binding ?? live, all ?? bindings, now);

Check(G.Outcome.Eligible, Test(empty, aOrder, stock), "first exact stock quote");
Check(G.Outcome.Unavailable, Test(empty, aOrder, stock with { Units = null }), "unknown is not empty");
Check(G.Outcome.Insufficient, Test(empty, aOrder, stock with { Units = 0 }), "known empty");
Check(G.Outcome.Unavailable, Test(empty, aOrder, stock with { Units = -1 }), "invalid counts are not empty");
Check(G.Outcome.Unavailable, Test(empty, aOrder, stock with { Owner = "other" }), "foreign owner");
Check(G.Outcome.Unavailable, Test(empty, aOrder, stock with { Site = "other" }), "wrong exact site");
Check(G.Outcome.Unavailable, Test(empty, aOrder, stock with { Grid = new object() }), "old grid reference");
Check(G.Outcome.Unavailable, Test(empty, aOrder, stock with { Variant = "variant-2" }), "variants not fungible");
Check(G.Outcome.Unavailable, Test(empty, aOrder, stock with { Record = "other" }), "wrong record");
Check(G.Outcome.Unavailable, Test(empty, aOrder, stock, otherLive), "cross bind wrong site");
Check(G.Outcome.Unavailable, Test(empty, aOrder, stock, all: [live]), "missing other bound site cannot exclude alias");
Check(G.Outcome.Unavailable, Test(empty, aOrder, stock, all: [live, otherLive with { Grid = grid }]), "same native grid at two site keys");
Check(G.Outcome.Stale, Test(empty, aOrder, stock with { Lineage = "other" }), "different save lineage");
Check(G.Outcome.Stale, Test(empty, aOrder, stock, now: 111), "stale physical sample");
Check(G.Outcome.Stale, Test(empty, aOrder, stock with { Tick = 300 }, now: 300), "expired at exact deadline");
var aHeld = B.Next(scope, empty, empty.Revision, aOrder) ?? throw new Exception("fixture");
Check(G.Outcome.Stale, Test(aHeld, bOrder, stock), "old sample cannot admit second order");
var current = stock with { Revision = aHeld.Revision };
Check(G.Outcome.Insufficient, Test(aHeld, bOrder, current), "two counters contend for same physical 3");
Check(G.Outcome.Eligible, Test(aHeld, Order(b, 3, 1), current), "one unit remains after exact queued 2");
Check(G.Outcome.Eligible, Test(aHeld, bOrder, current with { Units = 4 }), "exact total fits");
Check(G.Outcome.Eligible, Test(aHeld, Order(b, 4, 3, "variant-2"), current with { Variant = "variant-2" }), "unrelated variant is not held");
Check(G.Outcome.Eligible, Test(aHeld, Order(x, 5, 3), current with { Site = x.Depot, Grid = other }, otherLive), "independent depot is not held");
Check(G.Outcome.Refused, Test(aHeld, aOrder, current), "order cannot be accepted again");
var origin = new C.NativeOrigin(a.Depot, "synthetic-store", a.Owner, 100);
var moved = new C.Snapshot(C.Version, aOrder.Offer, aOrder.Porter, aOrder.Offer.Order.ToString("N"),
    0, 150, C.Stage.InTransit, null, origin);
var departed = B.Next(scope, aHeld, aHeld.Revision, aOrder with { Phase = B.Stage.InTransit, Physical = moved }) ??
    throw new Exception("fixture custody");
Check(G.Outcome.Eligible, Test(departed, bOrder, stock with { Revision = departed.Revision, Tick = 151, Units = 2 }, now: 151),
    "in-transit goods already absent from physical count; do not subtract them again");
var voided = B.Next(scope, aHeld, aHeld.Revision, aOrder with { Phase = B.Stage.Voided }) ?? throw new Exception("fixture void");
Check(G.Outcome.Eligible, Test(voided, bOrder, stock with { Revision = voided.Revision }), "voided undelivered hold released");
Console.WriteLine($"M04_PHYSICAL_ADMISSION_STRUCTURAL cases={count} game=False productBound=False dispatch=False");
