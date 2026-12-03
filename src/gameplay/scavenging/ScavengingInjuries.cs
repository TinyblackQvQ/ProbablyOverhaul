using System;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Medical;
using ProbablyOverhaul.Players;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Settings;
using ProbablyOverhaul.Shop;

namespace ProbablyOverhaul.Scavenging;

public readonly struct WoundCondition
{
    public int Severity { get; }
    private readonly bool stabilized;
    public bool Stable => Severity == 0 || stabilized;
    public bool Fresh { get; }

    public WoundCondition(int severity, bool stable, bool fresh = false)
    {
        if (severity < 0) throw new ArgumentOutOfRangeException(nameof(severity));
        Severity = severity;
        stabilized = severity != 0 && stable;
        Fresh = severity != 0 && !stable && fresh;
    }
}

public static class ScavengingInjuries
{
    public static PlayerPropertyKey<WoundCondition> Condition { get; } = new("ps::player_property/scavenging/wound");
    private static readonly ResourceId Report = new("ps", "night_report", "wounds");
    public static WoundCondition Read(Player player) => player.Properties.GetOrDefault(Condition);

    public static void Injure(Player player, int severity)
    {
        if (severity < 0) throw new ArgumentOutOfRangeException(nameof(severity));
        if (severity == 0) return;
        var cell = player.Properties.GetProperty(Condition);
        cell.SetBase(new WoundCondition((int)Math.Min(int.MaxValue, (long)cell.BaseValue.Severity + severity), false, true));
    }

    // Wound modifiers override the whole condition. A dressing cannot change a forced condition.
    public static bool CanTreat(Player player) => player.Properties.TryGetProperty(Condition, out var wound) &&
        wound.ModifierCount == 0 && !wound.BaseValue.Stable;

    public static bool TryTreat(Player player, int healing)
    {
        if (healing < 0) throw new ArgumentOutOfRangeException(nameof(healing));
        if (!player.Properties.TryGetProperty(Condition, out var wound) || wound.ModifierCount != 0 || wound.BaseValue.Stable)
            return false;
        wound.SetBase(new WoundCondition(Math.Max(0, wound.BaseValue.Severity - healing), true));
        return true;
    }

    internal static void Configure(RegistrationPlan plan)
    {
        plan.OnRegister(BuiltInFlows.OutsideDestinations, writer =>
            writer.Edit(writer.Shop.OpenTransit).RegBefore(static (ref FunctionCall<ShopSession, bool> call) =>
            {
                if (Read(call.Arguments.Player).Severity > 5) call.Return(false);
            }));
        plan.OnRegister(PlayerPropertyRegistration.Flow, writer =>
        {
            writer.Define(Condition, default(WoundCondition), static (_, replacement) => replacement,
                new SettingCodec<WoundCondition>(WriteSnapshot, ReadSnapshot));
            writer.OnShopCreated(shop => shop.NightSettling.Subscribe(RecoverOvernight));
        });
        plan.OnPostRegister(BuiltInFlows.Items, writer =>
        {
            writer.ForShared<IDressingMaterial>(item => DressingUseRules.Attach(writer, item));
            var dressing = StockItem.Category("wound_dressing");
            if (writer.Categories.TryGet(dressing, out _))
                writer.ForCategories(item =>
                {
                    if (!writer.Items.TryGetShared<DressingUseRules>(item.Id, out _)) DressingUseRules.Attach(writer, item);
                }, dressing);
        });
    }

    private static JObject WriteSnapshot(WoundCondition condition)
    {
        var data = new JObject { ["severity"] = condition.Severity, ["stable"] = condition.Stable };
        if (condition.Fresh) data["fresh"] = true;
        return data;
    }

    private static bool ReadSnapshot(JToken token, out WoundCondition condition)
    {
        condition = default;
        bool fresh = false;
        if (token is not JObject record || !SettingCodecs.Integer.TryRead(record["severity"], out int severity) ||
            severity < 0 || !SettingCodecs.Boolean.TryRead(record["stable"], out bool stable) ||
            (record["fresh"] is JToken flag && !SettingCodecs.Boolean.TryRead(flag, out fresh))) return false;
        condition = new WoundCondition(severity, stable, fresh);
        return true;
    }

    private static void RecoverOvernight(ShopNightSettling night)
    {
        var shop = night.Shop;
        var cell = shop.Player.Properties.GetProperty(Condition);
        var current = cell.BaseValue;
        if (current.Severity == 0) return;
        int before = current.Severity;
        if (before > 10 && !current.Stable) { Record(9, true, "stabilized"); return; }
        if (current.Stable)
        {
            before = Math.Min(10, before);
            int next = Math.Max(0, before - 4);
            Record(next, true, next == 0 ? "healed" : before > 5 && next <= 5 ? "mobility_regained" : "healing");
        }
        else if (GameplayRandom.Current.Next(100) < 10)
            Record(before + 1, false, before == 5 ? "mobility_lost" : before > 5 ? "major_worsening" : "minor_worsening");
        else if (GameplayRandom.Current.Next(100) < 50)
            Record(before, true, "stabilized");
        else if (current.Fresh)
            cell.SetBase(new WoundCondition(before, false));

        void Record(int severity, bool stable, string message)
        {
            cell.SetBase(new WoundCondition(severity, stable));
            shop.Get<ShopNightServices>().AddNightReportLine(shop.Texts.Bind(Report, message));
        }
    }
}
