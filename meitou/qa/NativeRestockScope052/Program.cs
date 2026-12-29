using System.Reflection;
using System.Reflection.Emit;
using System.Security.Cryptography;
using Meitou.Simulation.Items;
using Meitou.Simulation.Trading;
using LivingEconomyBridge.ConnectedOrder;

// Standalone executable. No World, game files, mod registration, patch or save access.
static class Audit
{
    static int checks;
    static void Check(bool yes, string name)
    {
        if (!yes) throw new Exception(name);
        ++checks;
        Console.WriteLine("PASS " + name);
    }
    static readonly Dictionary<ushort, OpCode> Opcodes = typeof(OpCodes).GetFields(BindingFlags.Public | BindingFlags.Static)
        .Where(f => f.FieldType == typeof(OpCode)).Select(f => (OpCode)f.GetValue(null)!).ToDictionary(o => unchecked((ushort)o.Value));
    static string[] Calls(Type type, string name)
    {
        var method = type.GetMethods(BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)
            .Single(m => m.Name == name);
        byte[] code = method.GetMethodBody()!.GetILAsByteArray()!;
        var calls = new List<string>();
        for (int i = 0; i < code.Length;)
        {
            ushort value = code[i++];
            if (value == 0xFE) value = (ushort)(0xFE00 | code[i++]);
            var op = Opcodes[value];
            var size = op.OperandType switch
            {
                OperandType.InlineNone => 0,
                OperandType.ShortInlineBrTarget or OperandType.ShortInlineI or OperandType.ShortInlineVar => 1,
                OperandType.InlineVar => 2,
                OperandType.InlineI8 or OperandType.InlineR => 8,
                OperandType.InlineSwitch => checked(4 + 4 * BitConverter.ToInt32(code, i)),
                OperandType.InlineMethod or OperandType.InlineField or OperandType.InlineType or OperandType.InlineTok or
                    OperandType.InlineSig or OperandType.InlineString or OperandType.InlineI or OperandType.InlineBrTarget or OperandType.ShortInlineR => 4,
                _ => throw new Exception("unsupported IL: " + op.OperandType)
            };
            if (op.OperandType == OperandType.InlineMethod)
            {
                var target = method.Module.ResolveMethod(BitConverter.ToInt32(code, i), type.GetGenericArguments(), method.GetGenericArguments())!;
                calls.Add(target.DeclaringType!.Name + "." + target.Name);
            }
            i += size;
        }
        Console.WriteLine(type.Name + "." + name + ": " + string.Join(" -> ", calls));
        return calls.ToArray();
    }
    static void InOrder(Type type, string name, params string[] expected)
    {
        var calls = Calls(type, name);
        int cursor = -1;
        foreach (string target in expected)
        {
            cursor = Array.FindIndex(calls, cursor + 1, call => call == target);
            Check(cursor >= 0, name + " contains ordered " + target);
        }
    }
    static void Main()
    {
        var assembly = typeof(Shop).Assembly;
        Console.WriteLine("Native assembly " + assembly.FullName + " SHA256=" + Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(assembly.Location))));
        var trade = assembly.GetType("Meitou.Simulation.Trading.TradeSystem", true)!;
        InOrder(trade, "RefillBuilding", "TradeSystem.ClearBoxes", "TradeSystem.ReportFill", "TradeSystem.PlaceFill");
        InOrder(trade, "PlaceFill", "TradeSystem.ClearBoxes", "HomeStock.Spread");
        InOrder(trade, "ClearBoxes", "ItemsGone.NoteCleared", "List`1.RemoveAll");
        InOrder(trade, "ReportFill", "StockFillFilters.Pass", "ItemCreatedObservers.ReportAll", "ItemCreatedObservers.ReportAll");
        InOrder(trade, "RefillSquad", "TradeSystem.ReportFill", "ItemsGone.NoteCleared", "ShopFiller.StockSquad");
        InOrder(trade, "RefillSquadBags", "TradeSystem.ReportFill", "TradeSystem.ClearBoxes", "ShopFiller.StockBoxes");
        InOrder(typeof(ShopFiller), "StockSquad", "List`1.RemoveAll", "ShopFiller.StockBoxes");
        // Synthetic detached objects only. Native StockBoxes returns null on empty regular/special fill before market access.
        var shop = new Shop { Terms = Trader.None, Fills = 2 };
        var real = new ItemInstance { Record = "scratch-tracked", Quantity = 3 };
        var unique = new ItemInstance { Record = "scratch-unique", Unique = true };
        shop.Stock.Items.Add(real); shop.Stock.Items.Add(unique);
        long? purse = ShopFiller.StockSquad(shop, new ShopFill([], [], null), null!);
        Check(!shop.Stock.Items.Contains(real), "native empty generated fill removes extant regular scratch row");
        Check(shop.Stock.Items.Count == 1 && ReferenceEquals(shop.Stock.Items[0], unique), "native empty fill preserves unique scratch object");
        Check(purse == null, "native empty fill returns no new purse");
        // Reuse existing whole-business authority, rather than invent a second genesis ledger.
        var row = new RestockAuthority.Observation("scratch-world", "scratch-business", true, true, false, 1);
        var ledger = RestockAuthority.EnrollExisting(row, 2)!;
        Check(RestockAuthority.Decide(ledger, row) == RestockAuthority.Decision.BlockPeriodicForThisScope, "historical authority blocks whole verified scope only");
        Check(RestockAuthority.Decide(ledger, row with { OwnedScopeAttested = false }) == RestockAuthority.Decision.LeaveNative, "unrelated owner remains native");
        Check(RestockAuthority.Decide(ledger, row with { NativeBusiness = "other" }) == RestockAuthority.Decision.StopManagedActions, "different physical business refused");
        Check(RestockAuthority.EnrollExisting(row with { NativeFillCount = 0 }, 3) is null, "cannot enroll before verified initial fill");
        Check(RestockAuthority.Decide(ledger, row with { NativeFillCount = 2 }) == RestockAuthority.Decision.StopManagedActions, "unexpected refill forbids managed actions");
        Console.WriteLine("PASS total=" + checks + "; no mounted suppression");
    }
}
