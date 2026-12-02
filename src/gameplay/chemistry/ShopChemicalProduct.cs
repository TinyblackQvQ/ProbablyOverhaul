using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Shop;

namespace ProbablyOverhaul.Chemistry;

/// <summary>Street-grade dry products retain their individual composition through sale, dissolution and blending.</summary>
internal sealed class ShopChemicalProduct : ItemComponent, IBlendableIngredient, IItemNewInstanceInitializer, IItemStateComponent,
    IFinishedChemical, IEditableItemLabel, IItemUnitValue, Trading.IItemValueBasis
{
    private GameLiquid sample;
    private readonly Chemical active;
    private readonly int volume, minPurity, maxPurity, finalActive;
    internal ShopChemicalProduct(ChemicalCatalog catalog,Chemical active,int volume,int minPurity,int maxPurity,int finalActive,
        IReadOnlyList<ItemLabelChoice> options, I18n.TextRef title)
    {
        this.options = options; Title = title;
        sample = new GameLiquid(catalog); this.active = active; this.volume = volume;
        this.minPurity = minPurity; this.maxPurity = maxPurity; this.finalActive = finalActive;
    }
    internal static readonly string[] Grades = { "lab_pure", "pharma_grade", "near_pharma", "street_standard", "cut_product", "junk_grade", "starch_grade" };
    private static readonly int[] thresholds = { 99, 90, 80, 60, 45, 30, 0 };
    private static readonly int[] premiums = { 135, 85, 40, 0, -45, -75, -95 };
    internal static void Configure(RegistrationPlan plan)
    {
        IReadOnlyList<ItemLabelChoice> grades = null;
        I18n.TextRef purityTitle = null;
        Product("dream_dust", "Dream Dust", 18, "dream_cap_extract", 2000,
            new[] { "medical", "substance", "narcotic" }, restriction: 2, cover: 1);
        Product("nightmare_dust", "Nightmare Dust", 36, "nightmare_extract", 4000, new[] { "poison" }, restriction: 3);
        Product("caffeine_pill", "Caffeine Pill", 10, "caffeine", 5000, new[] { "medical", "household_good" });
        Product("zyanide_pill", "Zyanide Pill", 33, "zyanide", 600, new[] { "poison" }, restriction: 2, finalActive: 1000);
        Product("birth_control_pill", "Birth Control Pill", 15, "contraceptive", 100, new[] { "medical" });
        Product("fanta_pill", "Fanta Pill", 12, "fanta", 500, new[] { "medical", "substance", "narcotic" }, restriction: 3, cover: 3);
        Product("pink_alt_injector", "NoMore Injector", 50, "nomore", 4000, new[] { "medical" },
            width: 4, cover: 1, minPurity: 45, maxPurity: 60, relief: true);

        void Product(string id, string name, int price, string ingredient, int volume, string[] categories,
            int width = 1, int restriction = 0, int cover = 0, int minPurity = 60, int maxPurity = 80,
            int finalActive = 0, bool relief = false)
        {
            var sprite = StockItem.Art(id);
            var footprint = width == 1 ? ShapeGrid.SingleCell : ShapeGrid.Rectangle(width, 1);
            Chemical active = null;
            plan.OnRegister(FinishingRecipe.Definitions, w =>
            {
                var texts = w.Texts.ForSource(w.Source);
                grades ??= BindGrades(texts);
                purityTitle ??= texts.Bind(new ResourceId(w.Source,"label","chemical_purity"),"title","Chemical purity");
                active = w.Chemicals.Get(new ResourceId(w.Source,"chemical",ingredient));
                var product = StockItem.Item(id);
                FinishingQuote Quote(IItemLiquid batch, long baseValue)
                {
                    int grade = GradeOf(batch, active);
                    return new FinishingQuote(grades[grade].Caption, ValueAtGrade(baseValue, grade));
                }
                w.Register(new FinishingRecipe(new ResourceId(w.Source,"finishing_recipe",id),product,
                    texts.Bind(product,"name",name),volume,true,active,sprite,footprint,Quote));
            });
            plan.OnRegister(BuiltInFlows.Items, w =>
            {
                var def = StockItem.Define(w,id,name,price,sprite,footprint.Width,footprint.Height,b =>
                {
                    var mix = new ShopChemicalProduct(w.Chemicals,active,volume,minPurity,maxPurity,finalActive,grades,purityTitle);
                    b.Add<IBlendableIngredient>(mix);
                    b.Add<IFinishedChemical>(mix);
                    b.Add<IEditableItemLabel>(mix);
                    b.Add<IItemUnitValue>(mix);
                    b.Add<Trading.IItemValueBasis>(mix);
                    b.Add<IItemTargetTool>(new SolubleIngredient());
                    if (cover > 0) b.Add<IPlayerItemUse>(new NarcoticUse(active,cover,relief));
                },categories);
                if (restriction > 0) Contraband.Mark(def,w.Categories.Get(StockItem.Category("contraband")),restriction);
            });
        }
    }
    private readonly IReadOnlyList<ItemLabelChoice> options;
    internal static IReadOnlyList<ItemLabelChoice> BindGrades(I18n.TextCatalog texts) =>
        Array.AsReadOnly(Array.ConvertAll(Grades, grade => new ItemLabelChoice(grade,
            texts.Bind(new ResourceId("ps","chemical_grade",grade),"name",grade.Replace('_',' ')),premiums[Array.IndexOf(Grades,grade)])));
    private int? printedGrade;
    private int actualGrade;
    public void ExplainValue(Action<Trading.TradePriceLine> record)
    {
        var choice = options[EffectiveGrade];
        Trading.TradePriceReasons.Percent(record, choice.Caption, choice.ValueModifier ?? 0);
    }
    public int EffectiveGrade => PurityExposed ? ActualGrade : LabelGrade;
    private static int GradeOf(IItemLiquid sample, Chemical active)
    {
        long amount = sample.GetAmount(active)*100L;
        int grade = 0;
        while (grade < thresholds.Length - 1 && amount < sample.Volume*(long)thresholds[grade]) grade++;
        return grade;
    }
    private static long ValueAtGrade(long baseValue, int grade) =>
        (long)Math.Clamp(decimal.Round(baseValue * (100m + premiums[grade]) / 100m), 0, long.MaxValue);
    public ResourceId LabelId => new("ps","label","chemical_purity");
    public Dialogue.DialogueText Title { get; }
    public IReadOnlyList<ItemLabelChoice> Choices => options;
    public string SelectedId => Grades[LabelGrade];
    public long BaseValue => Owner.Definition.DefaultUnitValue;
    public long UnitValue => ValueAtGrade(BaseValue, EffectiveGrade);
    public bool TrySelect(string id)
    {
        int index = Array.IndexOf(Grades,id);
        if (index < 0) return false;
        if (printedGrade != index || PurityExposed) { printedGrade = index; PurityExposed = false; MarkDataChanged(); }
        return true;
    }
    public IComposableMatter Composition => sample;
    public Chemical ActiveIngredient => active;
    public int ActualGrade => actualGrade;
    public int LabelGrade => printedGrade ?? ActualGrade;
    public bool PurityExposed { get; private set; }
    public bool TryExposePurity()
    {
        if (PurityExposed || LabelGrade >= ActualGrade) return false;
        PurityExposed = true;
        MarkDataChanged();
        return true;
    }
    public void SetBatch(IItemLiquid batch)
    {
        if (batch == null || !ReferenceEquals(batch.Catalog, sample.Catalog) || batch.Volume != volume)
            throw new ArgumentException("Incorrect batch for this product.", nameof(batch));
        sample.CopyFrom(batch);
        printedGrade = null;
        PurityExposed = false;
        actualGrade = GradeOf(sample, active);
        MarkDataChanged();
    }
    public bool MatchLabel()
    {
        if (LabelGrade == actualGrade) return false;
        printedGrade = null;
        PurityExposed = false;
        MarkDataChanged();
        return true;
    }
    internal static void RollBatch(GameLiquid sample, Chemical active, int volume, int minPurity, int maxPurity)
    {
        int amount = GameplayRandom.Current.Next(volume * minPurity / 100, volume * maxPurity / 100);
        sample.SetAmount(active, amount);
        int left = volume - amount;
        foreach (string id in new[] { "physical_contaminant", "chemical_contaminant", "starch" })
        {
            amount = id == "starch" ? left : GameplayRandom.Current.Next(left + 1);
            sample.SetAmount(sample.Catalog.Get(new ResourceId("ps", "chemical", id)), amount);
            left -= amount;
        }
    }

    public void InitializeNew()
    {
        RollBatch(sample, active, volume, minPurity, maxPurity);
        actualGrade = GradeOf(sample, active);
        if (finalActive > 0)
        {
            printedGrade = actualGrade;
            sample.SetAmount(active, finalActive);
            actualGrade = GradeOf(sample, active);
        }
    }
    public string StateKey => "ps::component/dry_chemical_product";
    public int SchemaVersion => 1;
    public JObject SaveData()
    {
        var document = new ItemDataDocument();
        var data = LiquidSampleData.Write(sample, document);
        document.AddHeaders(data);
        if (printedGrade is int index) data["label"] = Grades[index];
        if (PurityExposed) data["exposed"] = true;
        return data;
    }
    public void ReadData(JObject data, int version)
    {
        if (version != 1) throw new ArgumentException("Unknown dry product schema.");
        sample = LiquidSampleData.Read(data, sample.Catalog, new ItemDataDocument(data));
        actualGrade = GradeOf(sample, active);
        printedGrade = null;
        PurityExposed = false;
        if (data["label"] is JValue grade && !TrySelect(grade.Value<string>())) throw new ArgumentException("Unknown chemical grade.");
        if (data.Value<bool>("exposed") && !TryExposePurity()) throw new ArgumentException("Invalid exposed purity.");
    }
}

internal sealed class SolubleIngredient : ItemComponent, IItemTargetTool
{
    public bool CanUseOn(IGameItem target) => Prepare(target, out _, out _, out _);

    private bool Prepare(IGameItem target, out IComposableMatter sample, out ILiquidContainer receiver, out long capacity)
    {
        sample = null;
        receiver = null;
        capacity = 0;
        if (Owner?.Lifecycle != ItemLifecycle.Alive || target?.Lifecycle != ItemLifecycle.Alive ||
            ReferenceEquals(Owner, target) || !Owner.TryGet<IBlendableIngredient>(out var ingredient) ||
            !target.TryGet(out receiver)) return false;
        sample = ingredient.Composition;
        capacity = target.TryGet<ILiquidCapacity>(out var limit) ? limit.Microlitres : long.MaxValue;
        return sample.Volume > 0 && sample.Volume <= capacity && receiver.Contents.Volume <= capacity &&
            ReferenceEquals(sample.Catalog, receiver.Contents.Catalog);
    }

    public bool TryUseOn(IGameItem target)
    {
        if (!Prepare(target, out var sample, out var receiver, out long limit)) return false;
        var current = receiver.Contents;
        var result = new GameLiquid(current.Catalog, current.Temperature);
        result.CopyFrom(current);
        long displaced = current.Volume - (limit - sample.Volume);
        if (displaced > 0) LiquidPortion.Withdraw(result, checked((int)displaced));
        for (int i = 0; i < sample.Catalog.Count; i++)
        {
            var part = sample.Catalog.GetAt(i);
            int amount = sample.GetAmount(part);
            if (amount == 0) continue;
            result.SetAmount(part, checked(result.GetAmount(part) + amount));
        }
        result.SetTemperature(current.Temperature);
        return receiver.SetContents(result, () => { Owner.Destroy(); return true; });
    }
}
