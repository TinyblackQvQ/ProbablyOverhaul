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

    public WoundCondition(int severity, bool stable)
    {
        if (severity < 0) throw new ArgumentOutOfRangeException(nameof(severity));
        Severity = severity;
        stabilized = severity != 0 && stable;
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
        cell.SetBase(new WoundCondition((int)Math.Min(int.MaxValue, (long)cell.BaseValue.Severity + severity), false));
    }

    internal static void Configure(RegistrationPlan plan)
    {
        plan.OnRegister(PlayerPropertyRegistry.Flow, writer =>
        {
            writer.Define(Condition, default(WoundCondition), static (_, replacement) => replacement,
                new SettingCodec<WoundCondition>(static v => new JObject { ["severity"] = v.Severity, ["stable"] = v.Stable }, ReadSnapshot));
            writer.OnShopCreated(shop => shop.NightSettling.Subscribe(RecoverOvernight));
        });
        plan.OnPostRegister(BuiltInFlows.Items, writer =>
        {
            var medical = StockItem.Category("medical");
            if (!writer.Categories.TryGet(medical, out _)) return;
            writer.ForCategories(item =>
            {
                if (!writer.Items.TryGetShared<IDressingMaterial>(item.Id, out _)) return;
                var rules = new DressingUseRules(writer);
                writer.SetSharedComponent(item, rules);
                item.Extend(b => b.Set<IPlayerItemUse>(new DressingUse()));
            }, medical);
        });
    }

    private static bool ReadSnapshot(JToken token, out WoundCondition condition)
    {
        condition = default;
        if (token is not JObject record || !SettingCodecs.Integer.TryRead(record["severity"], out int severity) ||
            severity < 0 || !SettingCodecs.Boolean.TryRead(record["stable"], out bool stable)) return false;
        condition = new WoundCondition(severity, stable);
        return true;
    }

    private static void RecoverOvernight(ShopNightSettling night)
    {
        var shop = night.Shop;
        if (Read(shop.Player).Severity == 0) return;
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

        void Record(int severity, bool stable, string message)
        {
            cell.SetBase(new WoundCondition(severity, stable));
            shop.AddNightReportLine(shop.Texts.Bind(Report, message));
        }
    }
}
