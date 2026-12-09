using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.Presentation;

/// <summary>Canonical semantic section identifiers shared by tooltip blocks and graphical tooltip presenters.</summary>
public static class TooltipSections
{
    public const string Kind = "tooltip_section";

    public static readonly ResourceId Header = Vanilla("header");
    public static readonly ResourceId Status = Vanilla("status");
    public static readonly ResourceId Bonuses = Vanilla("bonuses");
    public static readonly ResourceId LearningModules = Vanilla("learning-modules");
    public static readonly ResourceId Attributes = Vanilla("attributes");
    public static readonly ResourceId Contents = Vanilla("contents");
    public static readonly ResourceId Purification = Vanilla("purification");
    public static readonly ResourceId Brewing = Vanilla("brewing");
    public static readonly ResourceId BrewingInfo = Vanilla("brewing-info");
    public static readonly ResourceId Energy = Vanilla("energy");
    public static readonly ResourceId Durability = Vanilla("durability");
    public static readonly ResourceId Progress = Vanilla("progress");
    public static readonly ResourceId Rewards = Vanilla("rewards");
    public static readonly ResourceId Commissions = Vanilla("commissions");
    public static readonly ResourceId Enabled = Vanilla("enabled");
    public static readonly ResourceId Planting = Vanilla("planting");
    public static readonly ResourceId Individual = Vanilla("individual");
    public static readonly ResourceId Genetics = Vanilla("genetics");
    public static readonly ResourceId Traits = Vanilla("traits");
    public static readonly ResourceId Equipment = Vanilla("equipment");
    public static readonly ResourceId Upgrades = Vanilla("upgrades");
    public static readonly ResourceId Quality = Vanilla("quality");
    public static readonly ResourceId Purity = Vanilla("purity");
    public static readonly ResourceId Authenticity = Vanilla("authenticity");
    public static readonly ResourceId Appraisal = Vanilla("appraisal");
    public static readonly ResourceId Tags = Vanilla("tags");
    public static readonly ResourceId Price = Vanilla("price");
    public static readonly ResourceId Market = Vanilla("market");
    public static readonly ResourceId Operation = Vanilla("operation");
    public static readonly ResourceId Other = Vanilla("other");
    public static readonly ResourceId Description = Vanilla("description");

    /// <summary>Build a namespaced custom tooltip section identifier.</summary>
    public static ResourceId Custom(string source, string id) => new(source, Kind, id);

    private static ResourceId Vanilla(string id) => new(ResourceId.VanillaSource, Kind, id);
}
