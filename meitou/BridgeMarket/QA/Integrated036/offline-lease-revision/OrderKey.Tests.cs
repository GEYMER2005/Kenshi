using System;
using System.IO;
using System.Text.Json;
using LivingEconomyBridge.Meitou;
string json=File.ReadAllText(args[0]);
var order=JsonSerializer.Deserialize<ScopedProcurementOrder>(json)??throw new InvalidDataException();
var expected="procurement-order-70E123DB262DB75CB3297D856A6E7548";
if(ScopedProcurementOrder.KeyFor(order)!=expected)
  throw new Exception($"q6 checkpoint identity changed: {ScopedProcurementOrder.KeyFor(order)}");
if(ScopedProcurementOrder.KeyFor(order with {OfflineCoverageTicks=3000})==expected)
  throw new Exception("Opt-in setting unexpectedly reuses legacy key");
Console.WriteLine("PASS q6 real saved sidecar key unchanged when option absent");
Console.WriteLine("PASS opt-in offline config has isolated sidecar key");
