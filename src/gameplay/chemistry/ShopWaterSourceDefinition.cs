using System;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;

namespace ProbablyOverhaul.Chemistry;

/// <summary>Registration-scoped faucet water source evaluated for each shop. Higher priority becomes the default when available.</summary>
public class ShopWaterSourceDefinition : FunctionDefinition
{
    public int Priority { get; }
    public HandlerSlot<Func<ShopSession, int>> ReadPurity { get; }
    public HandlerSlot<Func<ShopSession, bool>> IsAvailable { get; }
    public HandlerSlot<Func<ShopSession, string>> ReadFixtureText { get; }

    public ShopWaterSourceDefinition(
        ResourceId id,
        int priority,
        Func<ShopSession, int> readPurity,
        Func<ShopSession, bool> isAvailable,
        Func<ShopSession, string> readFixtureText = null)
        : base(id)
    {
        Priority = priority;
        ReadPurity = DefineFunction(readPurity ?? throw new ArgumentNullException(nameof(readPurity)), nameof(ReadPurity));
        IsAvailable = DefineFunction(isAvailable ?? throw new ArgumentNullException(nameof(isAvailable)), nameof(IsAvailable));
        ReadFixtureText = DefineFunction(readFixtureText ?? (static _ => ""), nameof(ReadFixtureText));
    }
}
