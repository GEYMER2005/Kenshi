using LivingEconomyBridge.Meitou;

int total = 0;
void Check(bool ok, string description)
{
    if (!ok) throw new Exception(description);
    Console.WriteLine("PASS " + description);
    total++;
}
var scope = new HashSet<string>(StringComparer.Ordinal) { "A", "B", "C" };
var book = new CityFlow(72, 40, 25);
var initial = book.Serialize("cfg");
Check(book.Factor("A", "test-item.mod", 4) == 1m, "no evidence => vanilla");
Check(book.Serialize("cfg").SequenceEqual(initial), "displaying a quote is read-only");
Check(book.Commit("A", "test-item.mod", 4, 25), "delivered sale to customer");
Check(book.Commit("B", "test-item.mod", 4, -25), "delivered sale to merchant");
Check(book.Factor("A", "test-item.mod", 4) == 1.15625m &&
      book.Factor("B", "test-item.mod", 4) == 0.84375m &&
      book.Factor("C", "test-item.mod", 4) == 1m, "three cities with higher / lower / unchanged quotes");
Check(book.Factor("A", "other.mod", 4) == 1m, "per-record isolation, including mod items");
Check(book.Factor("A", "test-item.mod", 40) == 1.078125m &&
      book.Factor("A", "test-item.mod", 76) == 1m, "pressure decays using game hours and expires");
Check(book.Commit("A", "test-item.mod", 4, -25) &&
      book.Factor("A", "test-item.mod", 4) == 1m, "same-hour buyback offsets original flow");
Check(book.Commit("A", "test-item.mod", 4, 150) &&
      book.Factor("A", "test-item.mod", 4) == 1.25m, "upper clamp");
Check(book.Commit("C", "test-item.mod", 4, -150) &&
      book.Factor("C", "test-item.mod", 4) == 0.75m, "lower clamp");
Check(!book.Commit("A", "test-item.mod", 4, 0) &&
      !book.Commit("A", "test-item.mod", -1, 25) &&
      !book.Commit("A", "test-item.mod", 4, int.MaxValue) &&
      !book.Commit("A", "\r", 4, 25), "invalid events do not enter flow");
var saved = book.Serialize("cfg");
var loaded = new CityFlow(72, 40, 25);
loaded.Deserialize(new MemoryStream(saved), "cfg", scope);
Check(!loaded.Disabled && loaded.Serialize("cfg").SequenceEqual(saved) &&
      loaded.Factor("B", "test-item.mod", 5) == book.Factor("B", "test-item.mod", 5), "cold state round trip");
var sorted = new CityFlow(72, 40, 25);
sorted.Commit("C", "test-item.mod", 4, -150);
sorted.Commit("B", "test-item.mod", 4, -25);
sorted.Commit("A", "test-item.mod", 4, 150);
Check(sorted.Serialize("cfg").SequenceEqual(saved), "order-independent serialization");
loaded.Deserialize(new MemoryStream(saved[..^1]), "cfg", scope);
Check(loaded.Disabled && loaded.Factor("A", "test-item.mod", 4) == 1m &&
      !loaded.Commit("A", "test-item.mod", 4, 5), "corruption disables pressure");
loaded.Deserialize(new MemoryStream(saved), "changed", scope);
Check(loaded.Disabled, "different scope or coefficients fail closed");
Check(StockPricing.Apply(long.MaxValue, 1.4m) == long.MaxValue &&
      StockPricing.Apply(0, 1.4m) == 0 && StockPricing.Apply(100, 0.75m) == 75 &&
      StockPricing.Apply(100, 1.25m) == 125, "engine price adjustment safe and rounded");
var bounded = new CityFlow(4, 40, 25);
for (int i = 0; i < CityFlow.MaxRows; i++)
    if (!bounded.Commit("A", "mod-item-" + i, 0, 1)) throw new Exception("Premature full market");
Check(!bounded.Commit("A", "one-more", 0, 1) &&
      bounded.Commit("A", "one-more", 4, 1) && bounded.Rows().Count() == 1, "bounded state evicts only expired rows");
Check(CityFlow.Hour(double.NaN) == -1 && CityFlow.Hour(8.99) == 8,
    "only actual valid game clock buckets count");
var clockBounded = new CityFlow(72, 40, 25);
Check(!clockBounded.Commit("A", "test-item.mod", (long)int.MaxValue + 1, 25) &&
      !clockBounded.Commit("A", "test-item.mod", long.MaxValue, 25) &&
      clockBounded.Factor("A", "test-item.mod", long.MaxValue) == 1m &&
      !clockBounded.Rows().Any(), "invalid future game hours cannot enter a save");
Check(clockBounded.Commit("A", "test-item.mod", int.MaxValue, 25), "last representable game hour accepted");
var clockRoundTrip = new CityFlow(72, 40, 25);
clockRoundTrip.Deserialize(new MemoryStream(clockBounded.Serialize("cfg")), "cfg", scope);
Check(!clockRoundTrip.Disabled && clockRoundTrip.Factor("A", "test-item.mod", int.MaxValue) ==
      clockBounded.Factor("A", "test-item.mod", int.MaxValue), "maximum game hour survives cold load");
using var malformedSave = new MemoryStream();
using (var writer = new BinaryWriter(malformedSave, System.Text.Encoding.UTF8, leaveOpen:true))
{
    writer.Write(1); writer.Write("cfg"); writer.Write(false); writer.Write(1);
    writer.Write("bad\n"); writer.Write("test-item.mod"); writer.Write(4L); writer.Write(1);
}
malformedSave.Position=0;
clockRoundTrip.Deserialize(malformedSave,"cfg",new HashSet<string>{"bad\n"});
Check(clockRoundTrip.Disabled && !clockRoundTrip.Rows().Any(), "malformed town identifiers refuse even if caller scope includes them");
Console.WriteLine($"{total} checks passed");
