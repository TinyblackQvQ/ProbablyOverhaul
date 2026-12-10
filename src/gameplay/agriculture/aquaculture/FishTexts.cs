using System;
using System.Text;
using System.Text.RegularExpressions;
using ProbablyOverhaul.Chemistry;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.I18n;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Machines;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.Agriculture;

/// <summary>Localized aquaculture tooltip strings bound to <c>tooltip/aquaculture</c>.</summary>
internal sealed class FishTexts
{
    private static readonly Regex GenderToken = new(@"\[g:([^\|\]\[]*)\|([^\|\]\[]*)(?:\|([^\|\]\[]*))?\]", RegexOptions.Compiled);
    internal static readonly ResourceId TooltipId = new("ps", "tooltip", "aquaculture");
    private static readonly Lazy<FishTexts> fallback = new(CreateFallback);
    internal static FishTexts Fallback => fallback.Value;

    internal readonly TextRef Header, SexMale, SexFemale,
        StageRoe, StageFry, StageInfant, StageJuvenile, StageAdolescent, StageAdult, StageElder,
        Age, Health, Hunger, Meat,
        RoeEggs, RoeEggsHatch, WaterNeedClutch, FryCount, CarcassMeat,
        Diet, DietHerbivore, DietCarnivore, DietOmnivore,
        TraitIgnoresWaste, TraitSensitiveWaste, TraitAbsorbsContaminants, TraitPelletProof, TraitMeatGrowth,
        WaterNeed, PowerOutput, PowerStarving, PowerFromAdolescent,
        NextStage, OldAge, OldAgeIn, Eggs, EggsFull, EggsPausedHealing,
        PelletShare, PelletShareTrash, GrowthSpeed,
        StatusDead, StatusStarving, StatusMature, StatusSuffocating, StatusHungry, StatusNoWater,
        StatusLowWater, StatusPollutedWater, StatusToxicWater, StatusFertilized, StatusUnfertilized,
        StatusRaiseOnly, StatusGravid, StatusRecovering;

    private FishTexts(TextCatalog texts)
    {
        TextRef B(string field, string defaultText) => texts.Bind(TooltipId, field, defaultText);
        Header = B("header", "{0} {1} {2}");
        SexMale = B("sex_male", "Male");
        SexFemale = B("sex_female", "Female");
        StageRoe = B("stage_roe", "Roe");
        StageFry = B("stage_fry", "Fry");
        StageInfant = B("stage_infant", "Infant");
        StageJuvenile = B("stage_juvenile", "Juvenile");
        StageAdolescent = B("stage_adolescent", "Adolescent");
        StageAdult = B("stage_adult", "Adult");
        StageElder = B("stage_elder", "Elder");
        Age = B("age", "Age: {0} days ({1}g)");
        Health = B("health", "Health:");
        Hunger = B("hunger", "Hunger:");
        Meat = B("meat", "Meat: {0} kcal");
        RoeEggs = B("roe_eggs", "{0} eggs");
        RoeEggsHatch = B("roe_eggs_hatch", "{0} eggs, hatch in {1} days");
        WaterNeedClutch = B("water_need_clutch", "Needs {0} ml of tank water for the whole clutch");
        FryCount = B("fry_count", "{0} fry, become juveniles in {1} days");
        CarcassMeat = B("carcass_meat", "Meat left: {0}/{1} kcal");
        Diet = B("diet", "Diet: {0}");
        DietHerbivore = B("diet_herbivore", "Herbivore");
        DietCarnivore = B("diet_carnivore", "Carnivore");
        DietOmnivore = B("diet_omnivore", "Omnivore");
        TraitIgnoresWaste = B("trait_ignores_waste", "Unharmed by dirty water");
        TraitSensitiveWaste = B("trait_sensitive_waste", "Sensitive to dirty water");
        TraitAbsorbsContaminants = B("trait_absorbs_contaminants", "Cleans contaminants from the water");
        TraitPelletProof = B("trait_pellet_proof", "Does not suffer a penalty from eating Gutterflow Pellets");
        TraitMeatGrowth = B("trait_meat_growth", "Grows {0}% faster on meat");
        WaterNeed = B("water_need", "Needs {0} ml of tank water");
        PowerOutput = B("power_output", "Power {0} kJ a night to its RAS and each adjacent battery");
        PowerStarving = B("power_starving", "Starving: no power");
        PowerFromAdolescent = B("power_from_adolescent", "Makes power from adolescent (day {0})");
        NextStage = B("next_stage", "Next life stage in {0} days");
        OldAge = B("old_age", "Old age: may die any night");
        OldAgeIn = B("old_age_in", "Old age in {0} days");
        Eggs = B("eggs", "Eggs {0}/{1} g");
        EggsFull = B("eggs_full", "Eggs {0}/{1} g, full");
        EggsPausedHealing = B("eggs_paused_healing", "Eggs {0}/{1} g, paused until healed to {2}% health");
        PelletShare = B("pellet_share", "Pellets: {0}% of diet");
        PelletShareTrash = B("pellet_share_trash", "Pellets: {0}% of diet, meat is trash grade");
        GrowthSpeed = B("growth_speed", "Growing at {0}% speed on its recent diet");
        StatusDead = B("status_dead", "Dead");
        StatusStarving = B("status_starving", "Starving");
        StatusMature = B("status_mature", "Mature");
        StatusSuffocating = B("status_suffocating", "Suffocating");
        StatusHungry = B("status_hungry", "Hungry");
        StatusNoWater = B("status_no_water", "No Water");
        StatusLowWater = B("status_low_water", "Low Water");
        StatusPollutedWater = B("status_polluted_water", "Polluted Water");
        StatusToxicWater = B("status_toxic_water", "Toxic Water");
        StatusFertilized = B("status_fertilized", "Fertilized");
        StatusUnfertilized = B("status_unfertilized", "Unfertilized");
        StatusRaiseOnly = B("status_raise_only", "Raise only");
        StatusGravid = B("status_gravid", "Gravid");
        StatusRecovering = B("status_recovering", "Recovering");
    }

    internal static FishTexts Bind(TextCatalog texts) => new(texts);

    private static FishTexts CreateFallback() => Bind(new I18n.I18n().ForSource(ResourceId.VanillaSource));

    internal TextRef StageName(int stage) => stage switch
    {
        <= 0 => StageRoe,
        1 => StageFry,
        2 => StageJuvenile,
        3 => StageAdolescent,
        4 => StageAdult,
        _ => StageElder
    };

    internal static string ResolveGender(string value, bool? female) => GenderToken.Replace(value ?? "", m =>
        female switch
        {
            true => m.Groups[2].Value,
            false => m.Groups[1].Value,
            null => m.Groups[3].Success ? m.Groups[3].Value : m.Groups[1].Value
        });
}

public partial class FishStock : IItemInfoProvider
{
    public void WriteInfo(in ItemInfoContext context, IItemInfoWriter output)
    {
        if (context.Item == null || context.View != ItemInfoView.Details) return;
        var texts = Species.Texts ?? FishTexts.Fallback;
        WriteStatusBadges(context.Item, texts, output);
        switch (Form)
        {
            case FishForm.Roe: WriteRoeInfo(texts, output); break;
            case FishForm.Fry: WriteFryInfo(texts, output); break;
            default:
                WriteHeader(context.Item, texts, output);
                if (State.Dead) WriteCarcassInfo(texts, output);
                else WriteFishInfo(texts, output);
                break;
        }
    }

    private void WriteHeader(IGameItem item, FishTexts texts, IItemInfoWriter output)
    {
        string sex = State.Female ? texts.SexFemale.Value : texts.SexMale.Value;
        string stage = texts.StageName(Stage).Value;
        string name = Species.DisplayNameText?.Value ?? item.DisplayName;
        string header = FishTexts.ResolveGender(texts.Header.Format(sex, stage, name), State.Female).Trim();
        output.Add(new ItemInfoEntry("<color=#42D8D8>" + header + "</color>"));
    }

    private int EggTargetGrams => Form == FishForm.Fish && Species.EggGramsPerNight > 0 && Stage >= 4
        ? AnimalChance.Round(Species.Weights[Stage] * .15f)
        : 0;

    private bool IsGravidNow
    {
        get
        {
            int target = EggTargetGrams;
            return target > 0 && State.EggGrams >= target;
        }
    }

    private bool IsPelletProof =>
        Owner != null && Owner.TryGet<IHarvestableStock>(out var harvest) && harvest is FishHarvest fh && fh.PelletProof;

    private void WriteStatusBadges(IGameItem item, FishTexts texts, IItemInfoWriter output)
    {
        var badges = new StringBuilder();
        bool? gender = Form == FishForm.Fish ? State.Female : null;
        void AddBadge(bool active, TextRef label, string color)
        {
            if (active) badges.Append("<color=").Append(color).Append(">[").Append(FishTexts.ResolveGender(label.Value, gender)).Append("]</color> ");
        }
        if (State.Dead)
        {
            AddBadge(true, texts.StatusDead, "#E87070");
            output.Add(new ItemInfoEntry(badges.ToString().TrimEnd()));
            return;
        }
        var enclosure = AnimalEnclosure.Of(item);
        bool inTank = enclosure.TryGetHost<IAquaticHabitat>(out var habitat) && habitat.Enclosure.Contains(item);
        bool hasWaterTank = true, powered = true;
        float waterRatio = 1f, wastePercent = 0f;
        if (inTank && habitat is IAquaticHabitatConditions conditions)
            conditions.GetTankCondition(out hasWaterTank, out waterRatio, out wastePercent, out powered);

        bool willSuffocate = inTank ? !powered : Form != FishForm.Roe;
        AddBadge(willSuffocate, texts.StatusSuffocating, "#E87070");

        if (Form != FishForm.Roe)
        {
            if (State.Starving) AddBadge(true, texts.StatusStarving, "#E8A855");
            else if (State.Hunger < Species.MaxHunger * .75f) AddBadge(true, texts.StatusHungry, "#E8D055");
        }

        if (inTank)
        {
            if (!hasWaterTank)
                AddBadge(true, texts.StatusNoWater, "#E87070");
            else if (waterRatio < 1f)
                AddBadge(true, texts.StatusLowWater, waterRatio < .5f ? "#E87070" : "#E8D055");
            if (!Species.IgnoresWaste)
            {
                float sensitivity = Math.Max(.01f, Species.WasteSensitivity);
                float deathPct = 8f / sensitivity;
                float damagePct = 3f / sensitivity;
                if (wastePercent >= deathPct) AddBadge(true, texts.StatusToxicWater, "#E87070");
                else if (wastePercent > damagePct) AddBadge(true, texts.StatusPollutedWater, "#E8D055");
            }
        }

        if (Form == FishForm.Roe)
        {
            AddBadge(State.Fertilized, texts.StatusFertilized, "#7DD87D");
            AddBadge(!State.Fertilized, texts.StatusUnfertilized, "#42D8D8");
        }
        else if (Form == FishForm.Fish)
        {
            if (Stage >= 4)
            {
                bool canBreed = Species.BreedChance > 0 && Species.Roe.HasValue;
                AddBadge(true, canBreed ? texts.StatusMature : texts.StatusRaiseOnly, "#42D8D8");
            }
            AddBadge(IsGravidNow, texts.StatusGravid, "#7DD87D");
            bool recovering = Species.EggGramsPerNight > 0 && Stage >= 4 && State.Health < Species.MaxHealth * .9f;
            AddBadge(recovering, texts.StatusRecovering, "#E8A855");
        }
        if (badges.Length > 0) output.Add(new ItemInfoEntry(badges.ToString().TrimEnd()));
    }

    private void WriteRoeInfo(FishTexts texts, IItemInfoWriter output)
    {
        if (State.Fertilized)
            output.Add(new ItemInfoEntry(texts.RoeEggsHatch.Format(State.Count, Math.Max(0, Species.Days[1] - State.Age))));
        else
            output.Add(new ItemInfoEntry(texts.RoeEggs.Format(State.Count)));
        WriteHealthLine(texts, output);
        if (WaterLoad.WaterDemandMl > 0)
            output.Add(new ItemInfoEntry(texts.WaterNeedClutch.Format(WaterLoad.WaterDemandMl)));
    }

    private void WriteFryInfo(FishTexts texts, IItemInfoWriter output)
    {
        int toJuvenile = Math.Max(0, Species.Days[2] - State.Age);
        output.Add(new ItemInfoEntry(texts.FryCount.Format(State.Count, toJuvenile)));
        WriteHealthLine(texts, output);
        WriteHungerLine(texts, output);
        WritePelletLine(texts, output);
        WriteGrowthSpeedLine(texts, output);
        if (WaterLoad.WaterDemandMl > 0)
            output.Add(new ItemInfoEntry(texts.WaterNeedClutch.Format(WaterLoad.WaterDemandMl)));
    }

    private void WriteCarcassInfo(FishTexts texts, IItemInfoWriter output)
    {
        output.Add(new ItemInfoEntry(texts.Age.Format(State.Age, WeightGrams)));
        int total = Math.Max(State.CarcassKcal, MeatCalories);
        output.Add(new ItemInfoEntry(texts.CarcassMeat.Format(State.CarcassKcal, total)));
    }

    private void WriteFishInfo(FishTexts texts, IItemInfoWriter output)
    {
        output.Add(new ItemInfoEntry(texts.Age.Format(State.Age, WeightGrams)));
        WriteDietAndTraits(texts, output);
        WriteHealthLine(texts, output);
        WriteHungerLine(texts, output);
        WritePelletLine(texts, output);
        WriteGrowthSpeedLine(texts, output);
        if (WaterLoad.WaterDemandMl > 0)
            output.Add(new ItemInfoEntry(texts.WaterNeed.Format(WaterLoad.WaterDemandMl)));
        if (Species.StagePower != null)
        {
            if (GeneratedPower > 0) output.Add(new ItemInfoEntry("<color=#8EC8E8>" + texts.PowerOutput.Format(GeneratedPower) + "</color>"));
            else if (State.Starving) output.Add(new ItemInfoEntry("<color=#E8A855>" + texts.PowerStarving.Value + "</color>"));
            else output.Add(new ItemInfoEntry("<color=#8EC8E8>" + texts.PowerFromAdolescent.Format(Species.Days[3]) + "</color>"));
        }
        if (Stage < 5)
            output.Add(new ItemInfoEntry(texts.NextStage.Format(Math.Max(0, Species.Days[Stage + 1] - State.Age))));
        else if (State.Age >= Species.OldAge)
            output.Add(new ItemInfoEntry("<color=#E8A855>" + texts.OldAge.Value + "</color>"));
        else
            output.Add(new ItemInfoEntry(texts.OldAgeIn.Format(Species.OldAge - State.Age)));
        if (Species.EggGramsPerNight > 0 && Stage >= 4)
        {
            int target = EggTargetGrams;
            int current = AnimalChance.Round(State.EggGrams);
            if (IsGravidNow)
                output.Add(new ItemInfoEntry("<color=#7DD87D>" + texts.EggsFull.Format(current, target) + "</color>"));
            else if (State.Health < Species.MaxHealth * .9f)
                output.Add(new ItemInfoEntry("<color=#E8A855>" + texts.EggsPausedHealing.Format(current, target, 90) + "</color>"));
            else
                output.Add(new ItemInfoEntry(texts.Eggs.Format(current, target)));
        }
        if (MeatCalories > 0)
            output.Add(new ItemInfoEntry(texts.Meat.Format(MeatCalories)));
    }

    private void WritePelletLine(FishTexts texts, IItemInfoWriter output)
    {
        if (State.Eaten <= 0 || State.PelletKcal <= 0) return;
        float share = State.PelletKcal / State.Eaten;
        int pct = AnimalChance.Round(share * 100f);
        if (!IsPelletProof && share > .25f)
            output.Add(new ItemInfoEntry("<color=#E87070>" + texts.PelletShareTrash.Format(pct) + "</color>"));
        else
            output.Add(new ItemInfoEntry("<color=#E8D055>" + texts.PelletShare.Format(pct) + "</color>"));
    }

    private void WriteGrowthSpeedLine(FishTexts texts, IItemInfoWriter output)
    {
        float speed = 1f - .25f * State.IndustrialDiet + Species.MeatGrowthBonus * State.MeatDiet;
        if (Math.Abs(speed - 1f) < .001f) return;
        string color = speed < 1f ? "#E8D055" : "#7DD87D";
        output.Add(new ItemInfoEntry($"<color={color}>{texts.GrowthSpeed.Format(AnimalChance.Round(speed * 100f))}</color>"));
    }

    private void WriteHealthLine(FishTexts texts, IItemInfoWriter output)
    {
        if (Species.MaxHealth > 0)
            output.Add(new ItemInfoEntry($"{texts.Health.Value.TrimEnd()} ({Math.Round(State.Health)}/{Math.Round(Species.MaxHealth)})",
                Math.Clamp(State.Health, 0, Species.MaxHealth), Species.MaxHealth));
    }

    private void WriteHungerLine(FishTexts texts, IItemInfoWriter output)
    {
        if (Species.MaxHunger > 0)
            output.Add(new ItemInfoEntry($"{texts.Hunger.Value.TrimEnd()} ({Math.Round(State.Hunger)}/{Math.Round(Species.MaxHunger)})",
                Math.Clamp(State.Hunger, 0, Species.MaxHunger), Species.MaxHunger));
    }

    private void WriteDietAndTraits(FishTexts texts, IItemInfoWriter output)
    {
        string diet = Species.Diet switch
        {
            FishDiet.Herbivore => texts.DietHerbivore.Value,
            FishDiet.Carnivore => texts.DietCarnivore.Value,
            _ => texts.DietOmnivore.Value
        };
        output.Add(new ItemInfoEntry(texts.Diet.Format(diet)));
        if (Species.IgnoresWaste) output.Add(new ItemInfoEntry(texts.TraitIgnoresWaste.Value));
        else if (Species.WasteSensitivity > 1f) output.Add(new ItemInfoEntry(texts.TraitSensitiveWaste.Value));
        if (Species.Remediation > 0) output.Add(new ItemInfoEntry(texts.TraitAbsorbsContaminants.Value));
        if (Owner != null && Owner.TryGet<IHarvestableStock>(out var harvest) && harvest is FishHarvest fh && fh.PelletProof)
            output.Add(new ItemInfoEntry(texts.TraitPelletProof.Value));
        if (Species.MeatGrowthBonus > 0)
            output.Add(new ItemInfoEntry(texts.TraitMeatGrowth.Format(AnimalChance.Round(Species.MeatGrowthBonus * 100f))));
    }
}
