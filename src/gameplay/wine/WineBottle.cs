using System;
using System.Collections.Generic;
using ProbablyOverhaul.Content;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Chemistry;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Runtime;
using ProbablyOverhaul.Nutrition;
using ProbablyOverhaul.Shop;

namespace ProbablyOverhaul.Machines;

public enum WineStage { Preparing, Fermenting, Finished }
public enum WineStartResult { Started, AlreadyStarted, MissingIngredients, InsufficientLiquid, UnplacedIngredients, ContainerDeclined, RecipeDeclined }

public interface IWineBottle : IItemComponent
{
    WineStage Stage { get; }
    int FermentationRemaining { get; }
    int FermentationPower { get; }
    int Score { get; }
    int QualityTier { get; }
    ResourceId? RecipeId { get; }
    ResourceId? ResultWineId { get; }
    bool IsCounterfeit { get; }
    ulong AgeDays { get; }
    long UnitValue { get; }
    int AlcoholStrength { get; }
    int UnplacedCount { get; }
    SlotGrid IngredientGrid { get; }
    IGameItem GetIngredient(int x, int y);
    bool TryPutIngredient(IGameItem ingredient, int x, int y, int rotation = 0);
    bool TryTakeIngredient(int x, int y, out IGameItem ingredient);
    bool TryTakeUnplacedIngredient(int index, out IGameItem ingredient);
    WineStartResult TryStartFermentation(List<IGameItem> returnedIngredients);
    void AdvanceNight();
    void AdvanceAge(ulong days);
    void SetQualityTier(int qualityTier);
    void SetScore(int score);
    void SetBaseValue(int baseValue);
    bool TryEmptyUndrinkableWine();
}

public sealed class WineBottleDefinition : ItemDefinition
{
    private I18n.TextRef remainingText, ageText;
    private I18n.TextRef[] qualityLabels;
    public I18n.TextRef RemainingText { get => remainingText; set { RequireEditable(); remainingText = value; } }
    public I18n.TextRef AgeText { get => ageText; set { RequireEditable(); ageText = value; } }
    internal void SetQualityLabels(I18n.TextRef[] labels) { RequireEditable(); qualityLabels = labels; }
    internal I18n.TextRef QualityLabel(int tier) =>
        qualityLabels != null && qualityLabels.Length > 0 ? qualityLabels[Math.Clamp(tier, 0, qualityLabels.Length - 1)] : null;
    internal I18n.TextRef StartText, NoIngredientsText, NoWaterText;
    private Chemical alcoholSubstance;
    private readonly ShapeGrid shape;
    private readonly ChemicalScheduler chemistry;
    private readonly LiquidCapacity capacity;
    /// <summary>Product for recipes that only specify fermentation rules.</summary>
    public HandlerSlot<Func<WineFermentation, double, IItemLiquid>> DefaultProduct { get; }
    /// <summary>Optional substance whose remaining amount determines the dose of a drink.</summary>
    public Chemical AlcoholSubstance { get => alcoholSubstance; set { RequireEditable(); alcoholSubstance = value; } }
    public WineRecipeCatalog RecipeCatalog { get; }
    public HandlerSlot<Func<IGameItem, bool>> IngredientInputHandler { get; }
    public SlotGrid IngredientGrid { get; }
    public int CapacityMicrolitres { get; }
    /// <summary>Optional registration rule for membership derived from the bottle's fermentation stage.</summary>
    public HandlerSlot<Action<IGameItem, IWineBottle>> UpdateStageCategories { get; }
    /// <summary>Percentage value adjustment applied to finished wine based on its resolved quality.</summary>
    public HandlerSlot<Func<IGameItem, IWineBottle, int>> QualityValueModifier { get; }

    public static int DefaultQualityValueModifier(IGameItem item, IWineBottle wine)
    {
        if (wine == null || wine.Stage != WineStage.Finished || wine.IsCounterfeit) return 0;
        return wine.QualityTier switch
        {
            >= 5 => 75,
            4 => 50,
            3 => 25,
            2 => 0,
            1 => -15,
            _ => -100
        };
    }

    public WineBottleDefinition(ResourceId id, ShapeGrid shape, ChemicalScheduler chemistry, WineRecipeCatalog recipes,
        int capacityMicrolitres, int ingredientColumns, int ingredientRows, int emptyValue,
        Func<IGameItem, bool> acceptsIngredient = null, Func<WineFermentation, double, IItemLiquid> defaultProduct = null,
        Action<IGameItem, IWineBottle> stageCategories = null) : base(id)
    {
        if (capacityMicrolitres <= 0) throw new ArgumentOutOfRangeException(nameof(capacityMicrolitres));
        if (emptyValue < 0) throw new ArgumentOutOfRangeException(nameof(emptyValue));
        this.shape = shape ?? throw new ArgumentNullException(nameof(shape));
        this.chemistry = chemistry ?? throw new ArgumentNullException(nameof(chemistry));
        RecipeCatalog = recipes ?? throw new ArgumentNullException(nameof(recipes));
        IngredientInputHandler = CreateHandler<Func<IGameItem, bool>>("input/ingredient", acceptsIngredient ?? (_ => true));
        DefaultProduct = CreateHandler<Func<WineFermentation, double, IItemLiquid>>(nameof(DefaultProduct), defaultProduct ?? (static (_, _) => null));
        UpdateStageCategories = CreateHandler<Action<IGameItem, IWineBottle>>(nameof(UpdateStageCategories), stageCategories ?? (static (_, _) => { }));
        QualityValueModifier = CreateHandler<Func<IGameItem, IWineBottle, int>>("value/quality_modifier", DefaultQualityValueModifier);
        CapacityMicrolitres = capacityMicrolitres;
        capacity = new LiquidCapacity(capacityMicrolitres);
        IngredientGrid = new SlotGrid(0, ingredientColumns, ingredientRows);
        DefaultUnitValue = emptyValue;
    }

    protected override void AssembleComponents(ItemBuilder builder)
    {
        builder.Add<IItemShape>(new ItemShape(shape));
        builder.Add<ILiquidCapacity>(capacity);
        var bottle = new WineBottle(this, builder.Factory);
        new LiquidContainer(chemistry, maximumVolume: CapacityMicrolitres, acceptsIncrease: () => bottle.AcceptsLiquidIncrease).Register(builder);
        builder.Add<ILiquidPourPolicy>(bottle);
        builder.Add<ILiquidDiscardSource>(bottle);
        LiquidPourTarget.Register(builder);
        builder.Add<IWineBottle>(bottle);
        builder.Add<IUnplacedItemContents>(bottle.Reserve);
        builder.Add<IItemTargetTool>(bottle);
        builder.Add<IDrinkableAlcohol>(bottle);
        builder.Add<IPlayerItemUse>(new DrinkWine());
        builder.Add<IItemUnitValue>(bottle);
        builder.Add<Trading.IItemValueBasis>(bottle);
        builder.Add<IItemContents>(bottle);
        builder.Add<IItemGridStorage>(bottle);
        builder.Add<IItemInventoryPanel>(bottle);
        builder.Add<IItemCommands>(bottle);
        builder.Add<IItemProcessor>(bottle);
    }
}

/// <summary>Manual preparation and one advance per explicit overnight call.</summary>
public sealed partial class WineBottle : ItemComponent, IWineBottle, ILiquidPourPolicy, ILiquidDiscardSource, IItemTargetTool, IDrinkableAlcohol, IItemUnitValue, Trading.IItemValueBasis, IItemContents, ISlotStorageOwner, IItemDocumentStateComponent, IItemStateReadComplete, IItemRuntimeLifecycle, IFixedUpdatable, IItemProcessor, IItemInfoProvider
{
    private QuantityTooltip progressRow;
    public void WriteInfo(in ItemInfoContext context, IItemInfoWriter output)
    {
        if (Stage == WineStage.Fermenting && definition.RemainingText != null)
            output.Add(progressRow.Get(definition.RemainingText, 1 + (FermentationRemaining - 1) / FermentationPower, "0"));
        else if (Stage == WineStage.Finished && !IsCounterfeit && AgeDays > 0 && definition.AgeText != null)
            output.Add(progressRow.Get(definition.AgeText, AgeDays, "0"));
    }

    public IEnumerable<IGameItem> PhysicalChildren => ContainedItems;
    public IEnumerable<IGameItem> ContainedItems => storage.Items;
    private readonly WineBottleDefinition definition;
    private ILiquidContainer subscribed;
    private ILiquidContainer Container => subscribed ?? Owner.Get<ILiquidContainer>();
    private GameLiquid pendingProduct;
    private int? drainingValue;
    private int originalAlcohol;
    private bool wasDrinkable;
    private readonly IItemFactory factory;
    private readonly SlotStorage storage;
    private WineFermentation fermentation;
    internal IUnplacedItemContents Reserve => unplaced;
    private readonly PendingSlotItems<(int X, int Y)> unplaced = new();
    private bool starting;
    bool ILiquidPourPolicy.AcceptsPour => Stage == WineStage.Preparing && !starting;
    bool ILiquidPourPolicy.RequiresWholePour => Stage == WineStage.Finished;
    internal bool AcceptsLiquidIncrease => Stage == WineStage.Preparing || Stage == WineStage.Fermenting && deliveringProduct;
    private bool deliveringProduct;
    public bool CanUseOn(IGameItem target) => Stage == WineStage.Finished && LiquidTransfer.TransferAmount(Owner, target) > 0;
    public bool TryUseOn(IGameItem target)
    {
        if (!CanUseOn(target)) return false;
        drainingValue = 15;
        try
        {
            if (LiquidTransfer.Pour(Owner, target) == 0) return false;
            ItemSound.Play(Owner, PourSound.Pour);
            return true;
        }
        finally { drainingValue = null; }
    }

    public WineStage Stage { get; private set; }
    public int FermentationRemaining { get; private set; }
    public int FermentationPower { get; private set; } = 1;
    public int Score { get; private set; }
    public bool IsCounterfeit => fermentation?.IsCounterfeit ?? false;
    public ResourceId? RecipeId { get; private set; }
    public ResourceId? ResultWineId { get; private set; }
    public ulong AgeDays { get; private set; }
    public int UnplacedCount => unplaced.Count;
    public SlotGrid IngredientGrid => definition.IngredientGrid;
    public string StateKey => "probablystolen::component/wine_bottle";
    public int SchemaVersion => 5;
    public int QualityTier => fermentation?.QualityTier ?? 0;
    public int AlcoholStrength
    {
        get
        {
            if (Stage != WineStage.Finished) return 0;
            if (originalAlcohol == 0 || definition.AlcoholSubstance == null) return fermentation.AlcoholStrength;
            int remaining = Container.Contents.GetAmount(definition.AlcoholSubstance);
            return (int)((long)fermentation.AlcoholStrength * Math.Min(remaining, originalAlcohol) / originalAlcohol);
        }
    }
    public long BaseValue
    {
        get
        {
            if (Stage != WineStage.Finished) return reusedBottleValue ?? definition.DefaultUnitValue;
            ulong perDay = (ulong)Math.Max(0, fermentation.AgeValuePerDay.GetValueOrDefault());
            ulong baseVal = (ulong)Math.Max(0, fermentation.BaseValue);
            if (perDay == 0 || AgeDays == 0) return (long)baseVal;
            ulong remaining = ulong.MaxValue - baseVal;
            ulong ageBonus = AgeDays > remaining / perDay ? remaining : AgeDays * perDay;
            ulong total = baseVal + ageBonus;
            return total >= long.MaxValue ? long.MaxValue : (long)total;
        }
    }
    public long UnitValue
    {
        get
        {
            long basis = BaseValue;
            if (Stage != WineStage.Finished || basis <= 0) return basis;
            int modifier = definition.QualityValueModifier.Value(Owner, this);
            if (modifier == 0) return basis;
            decimal factor = Math.Max(0m, 100m + modifier) / 100m;
            return (long)Math.Clamp(decimal.Round(basis * factor), 0m, long.MaxValue);
        }
    }
    public void ExplainValue(Action<Trading.TradePriceLine> record)
    {
        if (Stage != WineStage.Finished) return;
        int modifier = definition.QualityValueModifier.Value(Owner, this);
        if (modifier == 0) return;
        var qualityLabel = definition.QualityLabel(QualityTier);
        if (qualityLabel != null) Trading.TradeQuoteText.Percent(record, qualityLabel, modifier);
        else Trading.TradeQuoteText.Percent(record, Trading.TradeQuoteText.Intrinsic, modifier);
    }
    private int? reusedBottleValue;

    internal WineBottle(WineBottleDefinition definition, IItemFactory factory)
    {
        this.definition = definition;
        this.factory = factory ?? throw new InvalidOperationException("A wine bottle requires an item factory.");
        var slots = new BasicSlot[checked(IngredientGrid.Width * IngredientGrid.Height)];
        for (int i = 0; i < slots.Length; i++) slots[i] = new BasicSlot();
        storage = new SlotStorage(slots, this);
    }

    public IGameItem GetIngredient(int x, int y)
    {
        if (!InBounds(x, y)) return null;
        var slot = storage.GetSlot(IngredientGrid.Index(x, y));
        return slot is ModuleOccupy occupied ? occupied.MainSlot.Item : slot.Item;
    }

    public bool TryPutIngredient(IGameItem ingredient, int x, int y, int rotation = 0)
    {
        RequireMutation();
        if (Stage != WineStage.Preparing || ingredient == null || ReferenceEquals(ingredient, Owner) ||
            !definition.IngredientInputHandler.Value(ingredient) ||
            !storage.TryPutGrid(ingredient, IngredientGrid, x, y, rotation))
            return false;
        RetryUnplaced();
        return true;
    }

    public bool TryTakeIngredient(int x, int y, out IGameItem ingredient)
    {
        RequireMutation();
        ingredient = null;
        if (!InBounds(x, y) || !storage.TryExport(IngredientGrid.Index(x, y), out ingredient))
            return false;
        RetryUnplaced();
        return true;
    }

    public bool TryTakeUnplacedIngredient(int index, out IGameItem ingredient)
    {
        RequireMutation();
        ingredient = null;
        if (!unplaced.TryTake(index, out ingredient)) return false;
        MarkDataChanged();
        return true;
    }

    public WineStartResult TryStartFermentation(List<IGameItem> returnedIngredients)
    {
        RequireMutation();
        if (returnedIngredients == null) throw new ArgumentNullException(nameof(returnedIngredients));
        if (Stage != WineStage.Preparing) return WineStartResult.AlreadyStarted;
        if (UnplacedCount != 0) return WineStartResult.UnplacedIngredients;
        starting = true;
        try { return StartFermentation(returnedIngredients); }
        finally { starting = false; }
    }

    private WineStartResult StartFermentation(List<IGameItem> returnedIngredients)
    {
        var placements = new SlotPlacement[storage.ItemCount];
        var items = new IGameItem[placements.Length];
        int count = 0;
        foreach (var placement in storage.Contents)
        {
            placements[count] = placement;
            items[count++] = placement.Item;
        }
        var container = Container;
        var input = container.Contents;
        var outcome = definition.RecipeCatalog.Resolve(new WineRecipeInput(items, input));
        if (outcome.Batch == null) return outcome.Result;

        var uses = new WineIngredientUse[placements.Length];
        int returnCount = 0;
        for (int i = 0; i < items.Length; i++)
        {
            uses[i] = outcome.Batch.IngredientUse(items[i]);
            if (uses[i] < WineIngredientUse.Keep || uses[i] > WineIngredientUse.Return)
                throw new InvalidOperationException("Invalid ingredient disposition in wine recipe " + outcome.RecipeId);
            if (uses[i] == WineIngredientUse.Return) returnCount++;
        }
        int capacity = checked(returnedIngredients.Count + returnCount);
        if (returnedIngredients.Capacity < capacity) returnedIngredients.Capacity = capacity;

        var product = outcome.Batch.Product ?? definition.DefaultProduct.Value(outcome.Batch.Fermentation, input.Temperature) ?? input;
        if (product.Catalog != input.Catalog || product.Volume == 0)
            return WineStartResult.ContainerDeclined;
        var batchLiquid = new GameLiquid(input.Catalog);
        batchLiquid.CopyFrom(product);
        int batchAlcohol = AlcoholIn(batchLiquid);
        bool ingredientsExported = false;
        int exported = 0;
        bool CommitBatch()
        {
            for (; exported < placements.Length; exported++)
            {
                if (uses[exported] == WineIngredientUse.Keep) continue;
                var ingredient = placements[exported];
                if (!storage.TryExport(ingredient.MainIndex, out var item) || !ReferenceEquals(item, ingredient.Item))
                    throw new InvalidOperationException("A fermentation ingredient unexpectedly left the bottle.");
            }
            pendingProduct = batchLiquid;
            originalAlcohol = batchAlcohol;
            fermentation = outcome.Batch.Fermentation;
            Score = fermentation.InitialScore;
            FermentationPower = fermentation.Power;
            FermentationRemaining = fermentation.Duration;
            RecipeId = outcome.RecipeId;
            ResultWineId = outcome.Batch.WineId;
            Stage = WineStage.Fermenting;
            ingredientsExported = true;
            return true;
        }
        List<Exception> errors = null;
        try
        {
            if (input.Volume == 0) CommitBatch();
            else if (!container.SetContents(new GameLiquid(input.Catalog, input.Temperature), CommitBatch))
                return WineStartResult.ContainerDeclined;
        }
        catch (Exception error) when (ingredientsExported)
        {
            // A post-commit observer failed. Complete ownership transfers before reporting it.
            errors = new List<Exception> { error };
        }
        catch
        {
            for (int i = 0; i <= exported && i < placements.Length; i++)
                if (uses[i] != WineIngredientUse.Keep && !storage.ContainsItem(items[i]))
                    KeepUnplaced(placements[i].OriginIndex, items[i]);
            throw;
        }

        try { MarkDataChanged(); } catch (Exception error) { (errors ??= new()).Add(error); }

        try { definition.UpdateStageCategories.Value(Owner, this); }
        catch (Exception error) { (errors ??= new List<Exception>()).Add(error); }
        for (int i = 0; i < items.Length; i++)
        {
            if (items[i].TryGet<IWineYeast>(out var yeast))
                try { yeast.OnFermentationCommit(this); }
                catch (Exception error) { (errors ??= new List<Exception>()).Add(error); }
        }
        for (int i = 0; i < items.Length; i++)
        {
            if (uses[i] == WineIngredientUse.Return) returnedIngredients.Add(items[i]);
            if (uses[i] == WineIngredientUse.Consume)
                try { items[i].Destroy(); }
                catch (Exception error) { (errors ??= new List<Exception>()).Add(error); }
        }
        if (outcome.Batch.OnCommit != null)
            try { outcome.Batch.OnCommit(this); }
            catch (Exception error) { (errors ??= new List<Exception>()).Add(error); }
        if (errors != null) throw new AggregateException("A fermentation start callback failed.", errors);
        return WineStartResult.Started;
    }

    private int AlcoholIn(IItemLiquid sample) => definition.AlcoholSubstance == null ? 0 : sample.GetAmount(definition.AlcoholSubstance);

    public void AdvanceNight() => ProcessOnce();
    bool IItemProcessor.ProcessOnce(ItemProcessTrigger trigger) => ProcessOnce();

    private bool ProcessOnce()
    {
        RequireMutation();
        if (Stage == WineStage.Fermenting)
        {
            if (FermentationRemaining <= FermentationPower)
            {
                var container = Container;
                if (container.Contents.Volume != 0) return false;
                starting = true;
                deliveringProduct = true;
                try
                {
                    if (!container.SetContents(pendingProduct, () =>
                    {
                        FermentationRemaining = 0;
                        Stage = WineStage.Finished;
                        Score = fermentation.FinishedScore;
                        pendingProduct = null;
                        return true;
                    })) return false;
                }
                finally
                {
                    deliveringProduct = false;
                    starting = false;
                    if (Stage == WineStage.Finished)
                    {
                        wasDrinkable = AlcoholStrength > 0;
                        definition.UpdateStageCategories.Value(Owner, this);
                        MarkDataChanged();
                    }
                }
                return true;
            }
            FermentationRemaining -= FermentationPower;
            MarkDataChanged();
            return true;
        }
        if (Stage != WineStage.Finished || !fermentation.AgeValuePerDay.HasValue) return false;
        AdvanceAge(1);
        return true;
    }

    public void AdvanceAge(ulong days)
    {
        RequireMutation();
        if (days == 0 || Stage != WineStage.Finished || fermentation.AgeValuePerDay == null) return;
        AgeDays = checked(AgeDays + days);
        MarkDataChanged();
    }

    public void SetQualityTier(int qualityTier)
    {
        RequireMutation(allowDuringStart: true);
        if (Stage == WineStage.Preparing || fermentation == null) throw new InvalidOperationException("Cannot change quality before fermentation starts.");
        if (qualityTier < 0) throw new ArgumentOutOfRangeException(nameof(qualityTier));
        if (fermentation.QualityTier == qualityTier) return;
        fermentation = fermentation.With(qualityTier: qualityTier);
        MarkDataChanged();
        definition.UpdateStageCategories.Value(Owner, this);
    }

    public void SetScore(int score)
    {
        RequireMutation(allowDuringStart: true);
        if (Stage == WineStage.Preparing || fermentation == null) throw new InvalidOperationException("Cannot change score before fermentation starts.");
        if (Score == score && (Stage == WineStage.Finished ? fermentation.FinishedScore == score : fermentation.InitialScore == score && fermentation.FinishedScore == score)) return;
        Score = score;
        fermentation = Stage == WineStage.Finished
            ? fermentation.With(finishedScore: score)
            : fermentation.With(initialScore: score, finishedScore: score);
        MarkDataChanged();
    }

    public void SetBaseValue(int baseValue)
    {
        RequireMutation(allowDuringStart: true);
        if (Stage == WineStage.Preparing || fermentation == null) throw new InvalidOperationException("Cannot change base value before fermentation starts.");
        if (baseValue < 0) throw new ArgumentOutOfRangeException(nameof(baseValue));
        if (fermentation.BaseValue == baseValue) return;
        fermentation = fermentation.With(baseValue: baseValue);
        MarkDataChanged();
    }

    public bool TryEmptyUndrinkableWine()
    {
        RequireMutation();
        if (Stage != WineStage.Finished || AlcoholStrength > 0) return false;
        return Drain(fermentation.EmptyValueAfterDiscard ?? 15);
    }

    public bool TryDrink(out int strength)
    {
        RequireMutation();
        strength = AlcoholStrength;
        if (strength > 0 && Drain(15)) return true;
        strength = 0;
        return false;
    }

    private bool Drain(int emptyValue)
    {
        var container = Container;
        drainingValue = emptyValue;
        try { return container.SetContents(new GameLiquid(container.Contents.Catalog, container.Contents.Temperature)); }
        finally { drainingValue = null; }
    }

    public bool CanDiscard => !starting && (Stage != WineStage.Preparing || Container.Contents.Volume > 0);
    public bool TryDiscard()
    {
        RequireMutation();
        if (!CanDiscard) return false;
        if (Container.Contents.Volume > 0 && !Drain(15)) return false;
        if (Stage != WineStage.Preparing) EmptyBottle(15);
        return true;
    }

    private void ContentsChanged(ILiquidContainer container)
    {
        if (Stage != WineStage.Finished || starting) return;
        if (container.Contents.Volume == 0)
        {
            EmptyBottle(drainingValue ?? fermentation.EmptyValueAfterDiscard ?? 15);
            return;
        }
        bool drinkable = AlcoholStrength > 0;
        if (wasDrinkable != drinkable)
        {
            wasDrinkable = drinkable;
            definition.UpdateStageCategories.Value(Owner, this);
        }
        MarkDataChanged();
    }

    private void EmptyBottle(int emptyValue)
    {
        Stage = WineStage.Preparing;
        RecipeId = ResultWineId = null;
        fermentation = null;
        pendingProduct = null;
        FermentationRemaining = 0;
        originalAlcohol = 0;
        wasDrinkable = false;
        Score = 0;
        AgeDays = 0;
        FermentationPower = 1;
        reusedBottleValue = emptyValue;
        MarkDataChanged();
        definition.UpdateStageCategories.Value(Owner, this);
    }

    private void RequireMutation(bool allowDuringStart = false)
    {
        if (Owner?.Lifecycle != ItemLifecycle.Alive) throw new InvalidOperationException("This wine bottle is not available.");
        Owner.Runtime?.RequireMainThread();
        if ((!allowDuringStart && starting) || Owner.MountState == ItemMountState.Mounting || Owner.MountState == ItemMountState.Unmounting)
            throw new InvalidOperationException("Cannot change wine during a fermentation or runtime transition.");
    }

    private bool InBounds(int x, int y) => (uint)x < (uint)IngredientGrid.Width && (uint)y < (uint)IngredientGrid.Height;

    protected override void OnCreated()
    {
        subscribed = Container;
        subscribed.Changed += ContentsChanged;
        storage.Start();
    }
    public void OnFixedUpdate(double elapsedSeconds) => storage.OnFixedUpdate(elapsedSeconds);
    public void OnMount(ItemRuntimeContext context) => storage.Mount(context);
    public void OnUnmount() => storage.Unmount();

    private void KeepUnplaced(int index, IGameItem item)
    {
        unplaced.Add((index % IngredientGrid.Width, index / IngredientGrid.Width), item);
        MarkDataChanged();
    }

    private void RetryUnplaced() => unplaced.Retry((position, item) =>
        definition.IngredientInputHandler.Value(item) && storage.TryPutGrid(item, IngredientGrid, position.X, position.Y, item.Shape.Rotation));

    public JObject SaveData() => SaveData(factory);

    public JObject SaveData(IItemFactory operationFactory)
    {
        var ingredients = new JArray();
        foreach (var slot in storage.Contents)
            ingredients.Add(SaveIngredient(operationFactory, slot.OriginIndex % IngredientGrid.Width, slot.OriginIndex / IngredientGrid.Width, slot.Item));
        foreach (var slot in unplaced.Entries)
            ingredients.Add(SaveIngredient(operationFactory, slot.Position.X, slot.Position.Y, slot.Item));
        return new JObject
        {
            ["stage"] = (int)Stage, ["remaining"] = FermentationRemaining, ["power"] = FermentationPower,
            ["score"] = Score, ["counterfeit"] = IsCounterfeit, ["age"] = AgeDays, ["emptyValue"] = reusedBottleValue,
            ["recipe"] = RecipeId.HasValue ? new JValue(RecipeId.Value.FullId) : JValue.CreateNull(),
            ["resultWine"] = ResultWineId.HasValue ? new JValue(ResultWineId.Value.FullId) : JValue.CreateNull(),
            ["ingredients"] = ingredients, ["originalAlcohol"] = originalAlcohol,
            ["pendingLiquid"] = pendingProduct == null ? JValue.CreateNull() : LiquidSampleData.Write(pendingProduct, operationFactory.Document),
            ["fermentation"] = fermentation == null ? JValue.CreateNull() : SaveFermentation(fermentation)
        };
    }

    private static JObject SaveIngredient(IItemFactory factory, int x, int y, IGameItem item) =>
        new JObject { ["x"] = x, ["y"] = y, ["item"] = factory.Save(item) };

    public void ReadData(JObject data, int schemaVersion) => ReadData(data, schemaVersion, factory);

    public void ReadData(JObject data, int schemaVersion, IItemFactory operationFactory)
    {
        if (starting) throw new InvalidOperationException("Cannot change wine data during fermentation startup.");
        if (schemaVersion != SchemaVersion || data == null || !(data["ingredients"] is JArray saved) ||
            data["counterfeit"]?.Type != JTokenType.Boolean)
            throw new ArgumentException("Invalid wine bottle state.", nameof(data));
        var stage = (WineStage)ReadInt(data, "stage");
        int remaining = ReadInt(data, "remaining"), power = ReadInt(data, "power");
        ulong age = ReadULong(data, "age");
        int score = ReadInt(data, "score");
        int? emptyValue = ReadNullableInt(data, "emptyValue");
        bool counterfeit = data.Value<bool>("counterfeit");
        if (stage < WineStage.Preparing || stage > WineStage.Finished || power <= 0 || emptyValue < 0 ||
            remaining < 0 || (stage == WineStage.Fermenting) != (remaining > 0) ||
            (stage == WineStage.Preparing && (score != 0 || counterfeit || power != 1)) ||
            (stage != WineStage.Finished && age != 0))
            throw new ArgumentException("Invalid wine fermentation progress.", nameof(data));

        ResourceId? recipe = null, resultWine = null;
        WineFermentation batch = null;
        if (stage != WineStage.Preparing)
        {
            recipe = ReadIdentifier(data, "recipe", "wine_recipe");
            resultWine = ReadIdentifier(data, "resultWine", "wine");
            if (!(data["fermentation"] is JObject rules))
                throw new ArgumentException("Missing wine fermentation rules.", nameof(data));
            batch = new WineFermentation(ReadInt(rules, "duration"), power, ReadInt(rules, "initialScore"),
                ReadInt(rules, "finishedScore"), ReadInt(rules, "quality"), ReadInt(rules, "strength"),
                ReadInt(rules, "baseValue"), ReadNullableInt(rules, "ageValuePerDay"),
                ReadNullableInt(rules, "emptyValueAfterDiscard"), counterfeit);
            if (remaining > batch.Duration ||
                (age != 0 && !batch.AgeValuePerDay.HasValue) ||
                score != (stage == WineStage.Finished ? batch.FinishedScore : batch.InitialScore))
                throw new ArgumentException("Invalid wine batch progress.", nameof(data));
        }
        else if (data["fermentation"]?.Type != JTokenType.Null || data["recipe"]?.Type != JTokenType.Null ||
             data["resultWine"]?.Type != JTokenType.Null)
            throw new ArgumentException("Preparing wine cannot have a saved batch.", nameof(data));

        int alcohol = ReadInt(data, "originalAlcohol");
        if (alcohol < 0) throw new ArgumentException("Invalid initial alcohol amount.", nameof(data));
        GameLiquid pending = null;
        if (stage == WineStage.Fermenting)
        {
            if (data["pendingLiquid"] is not JObject sample) throw new ArgumentException("Missing fermenting liquid.", nameof(data));
            pending = LiquidSampleData.Read(sample, Container.Contents.Catalog, operationFactory.Document);
            if (pending.Volume == 0)
                throw new ArgumentException("Invalid fermenting volume.", nameof(data));
        }
        unplaced.Restore(saved, token =>
        {
            if (token is not JObject placement || placement["item"] is not JObject itemData)
                throw new ArgumentException("Invalid wine ingredient placement.", nameof(data));
            int x = ReadInt(placement, "x"), y = ReadInt(placement, "y");
            return ((x, y), operationFactory.Restore(itemData));
        }, storage.DestroyContents);
        pendingProduct = pending;
        originalAlcohol = alcohol;
        Stage = stage;
        FermentationRemaining = remaining;
        FermentationPower = power;
        AgeDays = age;
        Score = score;
        reusedBottleValue = emptyValue;
        fermentation = batch;
        RecipeId = recipe;
        ResultWineId = resultWine;
        MarkDataChanged();
        RetryUnplaced();
        if (Owner?.Lifecycle == ItemLifecycle.Alive) storage.Start();
    }

    void IItemStateReadComplete.AfterRead() => wasDrinkable = AlcoholStrength > 0;

    private static JObject SaveFermentation(WineFermentation batch) => new JObject
    {
        ["duration"] = batch.Duration, ["initialScore"] = batch.InitialScore, ["finishedScore"] = batch.FinishedScore,
        ["quality"] = batch.QualityTier, ["strength"] = batch.AlcoholStrength, ["baseValue"] = batch.BaseValue,
        ["ageValuePerDay"] = batch.AgeValuePerDay, ["emptyValueAfterDiscard"] = batch.EmptyValueAfterDiscard
    };

    private static int? ReadNullableInt(JObject data, string name) =>
        data[name]?.Type == JTokenType.Null ? (int?)null : ReadInt(data, name);

    private static int ReadInt(JObject data, string name) => data[name]?.Type == JTokenType.Integer ? data.Value<int>(name) :
        throw new ArgumentException("Expected an integer for wine field " + name + ".", nameof(data));

    private static ulong ReadULong(JObject data, string name)
    {
        if (data[name]?.Type != JTokenType.Integer)
            throw new ArgumentException("Expected a non-negative integer for wine field " + name + ".", nameof(data));
        decimal raw = data.Value<decimal>(name);
        if (raw < 0 || raw > ulong.MaxValue)
            throw new ArgumentException("Out-of-range integer for wine field " + name + ".", nameof(data));
        return (ulong)raw;
    }

    private static ResourceId ReadIdentifier(JObject data, string name, string kind)
    {
        if (data[name]?.Type != JTokenType.String)
            throw new ArgumentException("Expected a resource ID for wine field " + name + ".", nameof(data));
        var id = ResourceId.Parse(data.Value<string>(name));
        if (id.Kind != kind) throw new ArgumentException("Unexpected resource type for wine field " + name + ".", nameof(data));
        return id;
    }

    protected override void OnDestroyed()
    {
        if (subscribed != null) subscribed.Changed -= ContentsChanged;
        try { storage.DestroyContents(); }
        finally { unplaced.Clear(); }
    }
}
