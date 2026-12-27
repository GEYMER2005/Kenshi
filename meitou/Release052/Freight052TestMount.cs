using Meitou.Modding;

namespace LivingEconomyBridge.Meitou;

// Standalone QA entry point; the main release must link only the freight implementation.
public sealed class Freight052TestMount : IMod
{
    public void Initialize(ModContext context) => Freight052.Register(context);
}
