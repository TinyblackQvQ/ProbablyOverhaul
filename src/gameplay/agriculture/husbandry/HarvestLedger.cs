using System;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Components;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Players;
using ProbablyOverhaul.Settings;
using ProbablyOverhaul.Shop;

namespace ProbablyOverhaul.Agriculture;

public sealed class HarvestLedger : IAnimalHarvestLedger
{
    public static PlayerPropertyKey<long> Total { get; } = new("ps::player_property/husbandry/animals_butchered");
    public IWritableBaseProperty<long> Count { get; }
    private HarvestLedger(Player player) => Count = player.Get<PlayerProperties>().GetProperty(Total);

    internal static void Register(RegistrationPlan plan) => plan.OnRegister(PlayerPropertyRegistration.Flow, writer =>
    {
        writer.Define(Total, 0L, static (_, replacement) => replacement,
            new SettingCodec<long>(v => new JValue(v), ReadCount, v => v >= 0));
        writer.OnPlayerCreated(player => player.Set<IAnimalHarvestLedger>(new HarvestLedger(player)));
    });

    private static bool ReadCount(JToken token, out long result)
    {
        result = 0;
        if (token?.Type != JTokenType.Integer) return false;
        try { result = token.Value<long>(); return result >= 0; }
        catch (OverflowException) { return false; }
    }

    public void RecordAnimalButchered()
    {
        if (Count.BaseValue < long.MaxValue) Count.SetBase(Count.BaseValue + 1);
    }

    public static IAnimalHarvestLedger For(ISlotStorageOwner holder)
    {
        if (holder is IAnimalHarvestLedger ledger) return ledger;
        return holder is ShopGrid grid && grid.Session?.Player.TryGet<IAnimalHarvestLedger>(out var owner) == true ? owner : null;
    }
}
