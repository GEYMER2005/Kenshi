using LivingEconomyBridge.Meitou;
using Input = LivingEconomyBridge.Meitou.CivicInputGate052.Input;

static void Test(string name, bool expected, params Input[] input)
{
    if (CivicInputGate052.Ready(input) != expected)
        throw new Exception($"Input guard failed: {name}");
    Console.WriteLine($"PASS {name}");
}
Test("empty input list does not start staffed work", false);
Test("zero-rate rows alone are not a recipe", false, new Input(0, 0, 0));
Test("one stone is not a two-stone batch", false, new Input(2, 1, 0));
Test("exact native stone batch can be offered", true, new Input(2, 2, 0));
Test("nine wheat does not start ten-wheat batch", false, new Input(10, 9, 0));
Test("ten physical wheat qualifies without adding anything", true, new Input(10, 10, 0));
Test("all positive recipe inputs must be present", false, new Input(3, 3, 0), new Input(2, 1, 0));
Test("multiple separate exact recipe slots qualify", true, new Input(3, 3, 0), new Input(2, 2, 0));
Test("real fractional level can complete fractional recipe", true, new Input(2.5, 2, 0.5));
Test("corrupt or negative physical state refuses", false, new Input(1, double.NaN, 0));
Test("invalid zero-rate row cannot hide corrupt state", false, new Input(1, 1, 0), new Input(0, 1, -1));
Test("overflow and infinity refuse", false, new Input(1, double.MaxValue, double.MaxValue));