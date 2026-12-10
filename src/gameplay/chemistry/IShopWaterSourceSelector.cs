using System;
using System.Collections.Generic;
using ProbablyOverhaul.Components;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.Chemistry;

/// <summary>Selectable water line source registered on a shop's <see cref="IShopWaterSourceSelector"/>.</summary>
public sealed class ShopWaterSourceEntry
{
    public ResourceId Id { get; }
    public Func<int> ReadPurity { get; }
    public Func<bool> IsAvailable { get; }
    public Func<I18n.I18n, string> ReadFixtureText { get; }

    public ShopWaterSourceEntry(ResourceId id, Func<int> readPurity, Func<bool> isAvailable,
        Func<I18n.I18n, string> readFixtureText = null)
    {
        Id = id;
        ReadPurity = readPurity ?? throw new ArgumentNullException(nameof(readPurity));
        IsAvailable = isAvailable ?? throw new ArgumentNullException(nameof(isAvailable));
        ReadFixtureText = readFixtureText;
    }
}

/// <summary>Public contract for inspecting, extending, and switching a shop faucet's active water source.</summary>
public interface IShopWaterSourceSelector : IComponent
{
    IReadOnlyList<ShopWaterSourceEntry> Sources { get; }
    ResourceId? ActiveSourceId { get; }
    bool CanSwitch { get; }
    int Purity { get; }
    event Action SourceChanged;
    void RegisterSource(ShopWaterSourceEntry source);
    bool TrySelectSource(ResourceId sourceId);
    bool TryToggleSource();
    string ReadActiveFixtureText(I18n.I18n texts);
}
