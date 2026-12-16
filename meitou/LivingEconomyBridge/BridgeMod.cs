using Meitou.Modding;

namespace LivingEconomyBridge.Meitou;

public sealed class BridgeMod : IMod
{
    public void Initialize(ModContext context)
    {
        context.Log("READY 0.1.0-alpha.1; startup probe; economy changes disabled");
    }
}
