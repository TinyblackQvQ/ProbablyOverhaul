using System;
using System.Collections.Generic;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Presentation;
using ProbablyOverhaul.Rendering;
using ProbablyOverhaul.Shop;

namespace ProbablyOverhaul.Unity;

/// <summary>Visible rows for one item, with bounded refresh for providers whose output changes without a notification.</summary>
public class ShopItemInfoRows : IItemInfoWriter, I18n.ILanguageRoot
{
    private readonly List<ItemInfoEntry> rows = new();
    private readonly List<bool> changed = new();
    private readonly IReadOnlyList<TooltipBlockDefinition> configuredBlocks;
    private readonly TooltipBlockContext blockContext;
    private int written;
    private int readVersion, holderVersion, holderInformationVersion, itemCategoryVersion, baseCategoryVersion;
    private bool showAlleles, lastUnpaid;
    private const float MinChangedReadInterval = 0.1f;
    private float nextProviderRead, nextChangedRead, lastReadTime;
    private bool rebind;
    private System.Func<string, string> translate;
    private ItemInfoEntry statusSource, translatedStatus;
    private string title, plainTitle, description, plainDescription, flavor, plainFlavor, categoryLine;
    private int categoryVersion, definitionVersion;
    private float quoteReadTime;
    private long quotedValue, baseValue, itemValue;
    private int quoteVersion;
    private string quoteLine;
    private string unownedLine, pinnedLine;
    private long? boughtPrice;
    private string boughtLine, makerName, makerColor, makerLine, openHint;
    private System.Runtime.CompilerServices.ConditionalWeakTable<IGameItem, PlantScanText> scans;
    private PlantScanText currentScan;
    private int lastExtraVersion;
    private float lastMaxWidth = float.PositiveInfinity;
    private ShopSession lastShop;
    private ItemPossession lastViewer;
    private ItemInfoModifiers lastModifiers;
    private bool languageChanged;

    public ShopItemInfoRows(IReadOnlyList<TooltipBlockDefinition> blocks = null)
    {
        configuredBlocks = blocks;
        blockContext = new TooltipBlockContext(this);
    }

    void I18n.ILanguageRoot.OnLanguageChanged(I18n.LanguageChange _) => InvalidateLanguage();
    internal void InvalidateLanguage()
    {
        languageChanged = true;
        scans = null;
        currentScan = null;
    }

    private static string Styled(ref string previous, ref string cached, string value, string before, string after)
    {
        if (previous != value) { previous = value; cached = before + value + after; }
        return cached;
    }
    public bool HasProviders { get; private set; }
    public bool ScrollConsumed { get; private set; }
    public IGameItem SelectedItem { get; private set; }
    public ItemInfoView View { get; private set; }
    public int Count => rows.Count;
    public ItemInfoEntry this[int index] => rows[index];
    public bool RowChanged(int index) => changed[index];

    internal string ReadTitleText(IGameItem item, bool force)
    {
        string name = item.DisplayName;
        if (!string.IsNullOrEmpty(item.CustomName))
        {
            string original = item.Definition.NameSource?.Invoke(item) ?? item.Definition.DefaultName;
            if (force || plainTitle != name || original != originalName)
            {
                originalName = original; plainTitle = name;
                title = "<b><color=#C4C4B0>" + name + " (" + original + ")</color></b>";
            }
        }
        else
        {
            if (originalName != null) { plainTitle = null; originalName = null; }
            Styled(ref plainTitle, ref title, name, "<b><color=#C4C4B0>", "</color></b>");
        }
        return title;
    }

    internal bool TryReadUnownedText(bool unpaid, ShopViewResources visuals, bool force, out string line)
    {
        if (!unpaid || visuals?.UnownedHint == null) { line = null; return false; }
        if (force || unownedLine == null) unownedLine = "<color=#C07D7D>" + visuals.UnownedHint() + "</color>";
        line = unownedLine;
        return true;
    }

    internal bool TryReadManufacturerText(IGameItem item, bool force, out string name, out string color, out string line)
    {
        if (!item.TryGet<Trading.IItemManufacturer>(out var maker))
        {
            name = color = line = null;
            return false;
        }
        if (force || maker.Name.Value != makerName || maker.DisplayColor != makerColor)
        {
            makerName = maker.Name.Value; makerColor = maker.DisplayColor;
            makerLine = "<u><color=" + makerColor + ">" + makerName + "</color></u>";
        }
        name = makerName; color = makerColor; line = makerLine;
        return true;
    }

    internal bool TryReadPinnedText(IGameItem item, ShopViewResources visuals, bool force, out string line)
    {
        if (visuals?.PinnedHint == null || !Shop.InventoryOrganization.IsPinned(item))
        {
            line = null; return false;
        }
        if (force || pinnedLine == null) pinnedLine = "<color=#dba873>" + visuals.PinnedHint() + "</color>";
        line = pinnedLine;
        return true;
    }

    internal bool TryReadCategoriesText(IGameItem item, bool force, out string line)
    {
        var categories = item.Categories;
        if (force || categoryVersion != categories.Revision || definitionVersion != item.Definition.CategoryRevision)
        {
            var tags = new System.Text.StringBuilder();
            foreach (var category in categories.Enumerate())
            {
                if (!category.ShowInTooltip) continue;
                tags.Append("<color=").Append(category.TooltipColor).Append("> [").Append(category.DisplayName).Append("]</color>");
            }
            categoryLine = tags.ToString();
            categoryVersion = categories.Revision; definitionVersion = item.Definition.CategoryRevision;
        }
        line = categoryLine;
        return line?.Length > 0;
    }

    internal bool TryReadEstimatedValueText(IGameItem item, ShopViewResources visuals, bool force, float now, out string line)
    {
        if (visuals?.EstimatedValue == null) { line = null; return false; }
        long unit = item.UnitValue;
        int version = item.Components.InformationVersion;
        if (force || version != quoteVersion || unit != itemValue ||
            now >= quoteReadTime && item.TryGet<Trading.ITradeContents>(out _))
        {
            var (value, basis) = Trading.TradeValue.Estimate(item);
            if (force || value != quotedValue || basis != baseValue)
                quoteLine = value == 0 ? null : "<color=#42A28B>" + visuals.EstimatedValue(value, basis) + "</color>";
            quotedValue = value; baseValue = basis; itemValue = unit; quoteVersion = version;
            quoteReadTime = now + .25f;
        }
        line = quoteLine;
        return line != null;
    }

    internal bool TryReadBoughtPriceText(IGameItem item, ShopViewResources visuals, bool force, out string line)
    {
        if (quoteLine != null && visuals?.BoughtAt != null && item.TryGet<Trading.IItemAcquisition>(out var receipt) && receipt.LastPurchasePrice is > 0)
        {
            if (force || boughtPrice != receipt.LastPurchasePrice)
            {
                boughtPrice = receipt.LastPurchasePrice;
                boughtLine = "<color=#42a28b>" + visuals.BoughtAt(boughtPrice.Value) + "</color>";
            }
            line = boughtLine;
            return true;
        }
        line = null;
        return false;
    }

    internal bool TryReadGeneScanEntry(IGameItem item, bool scanned, ShopViewResources visuals, bool force, out ItemInfoEntry entry)
    {
        if (scanned && item != null && item.TryGet<Agriculture.IPlantGeneHost>(out var genome))
        {
            if (force || currentScan == null)
                currentScan = (scans ??= new()).GetValue(item, static _ => new PlantScanText());
            entry = currentScan.Read(genome, item, visuals?.Translate);
            return true;
        }
        currentScan = null;
        entry = default;
        return false;
    }

    internal bool TryReadDescriptionText(IGameItem item, out string line)
    {
        if (item?.Description is { Length: > 0 } text)
        {
            line = Styled(ref plainDescription, ref description, text, "<color=#C4C4B0>", "</color>");
            return true;
        }
        line = null;
        return false;
    }

    internal bool TryReadFlavorText(IGameItem item, out string line)
    {
        if (item != null && item.TryGet<Gameplay.IItemFlavorText>(out var note) && note.Text is { Length: > 0 } text)
        {
            line = Styled(ref plainFlavor, ref flavor, text, "<i><color=#88948A> ", "</color></i>");
            return true;
        }
        line = null;
        return false;
    }

    internal bool TryReadOpenHintEntry(IGameItem item, ShopViewResources visuals, bool force, out ItemInfoEntry entry)
    {
        if (visuals?.OpenItemHint != null && item != null && Shop.ItemWindows.CanOpen(item))
        {
            if (item.TryGet<Shop.IItemWindowHint>(out var action)) { entry = action.Hint; return true; }
            if (force || openHint == null) openHint = visuals.OpenItemHint();
            entry = new ItemInfoEntry(openHint, null, Presentation.ItemHintStyle.Action);
            return true;
        }
        entry = default;
        return false;
    }

    public bool Read(IGameItem item, ItemInfoView view, bool force = false, bool includeItemText = false,
        ShopViewResources visuals = null, bool unpaid = false, float unscaledTime = 0, ItemPossession viewer = null,
        ItemInfo extra = default, int extraVersion = 0, ShopSession shop = null, float maxWidth = float.PositiveInfinity,
        Func<string, float> measureWidth = null, ItemInfoModifiers modifiers = ItemInfoModifiers.None, float scrollDelta = 0f)
    {
        if (item?.Lifecycle != ItemLifecycle.Alive) item = null;
        bool extraChanged = lastExtraVersion != extraVersion || (extraVersion == 0 && !extra.IsEmpty && rows.Count == 0);
        bool widthChanged = lastMaxWidth != maxWidth && !(float.IsPositiveInfinity(lastMaxWidth) && float.IsPositiveInfinity(maxWidth));
        rebind = force || languageChanged || !ReferenceEquals(item, SelectedItem) || View != view || extraChanged ||
                 widthChanged || !ReferenceEquals(shop, lastShop) || !ReferenceEquals(viewer, lastViewer) || modifiers != lastModifiers;
        languageChanged = false;
        bool scanned = item != null && viewer?.Count(Agriculture.GeneScanner.Readout) > 0;
        if (includeItemText && item != null)
        {
            int version = item.Components.InformationVersion;
            var storage = item.Slots();
            int holder = storage?.Version ?? 0;
            int holderInformation = (storage?.Holder as IItemOwnedComponent)?.Owner?.Components.InformationVersion ?? 0;
            int categories = item.Categories.Revision, definition = item.Definition.CategoryRevision;
            // A component may read the clock or change externally without notifying its host.
            // Poll unchanged hovers at 4 Hz and pace continuous InformationVersion bursts at 10 Hz.
            bool infoChanged = readVersion != version || holderInformationVersion != holderInformation;
            bool stateChanged = holderVersion != holder || lastUnpaid != unpaid ||
                scanned != showAlleles || itemCategoryVersion != categories || baseCategoryVersion != definition;
            if (!rebind && !stateChanged)
            {
                if (!infoChanged && unscaledTime < nextProviderRead) return false;
                if (infoChanged && unscaledTime > lastReadTime && unscaledTime < nextChangedRead) return false;
            }
            readVersion = version;
            holderVersion = holder;
            holderInformationVersion = holderInformation;
            itemCategoryVersion = categories;
            baseCategoryVersion = definition;
            lastUnpaid = unpaid;
            lastReadTime = unscaledTime;
            nextChangedRead = rebind ? unscaledTime : unscaledTime + MinChangedReadInterval;
            nextProviderRead = unscaledTime + .25f;
        }
        else if (!rebind && item == null && rows.Count == 0) return false;
        lastExtraVersion = extraVersion;
        lastMaxWidth = maxWidth;
        lastShop = shop;
        lastViewer = viewer;
        lastModifiers = modifiers;
        showAlleles = scanned;
        translate = visuals?.UiText;
        SelectedItem = item;
        View = view;
        written = 0;
        anyChange = rebind;

        var activeBlocks = configuredBlocks ?? visuals?.TooltipBlocks ??
            shop?.Catalog.Results.Get(Content.BuiltInFlows.TooltipBlocks) ?? TooltipBlocks.Defaults;
        blockContext.Bind(item, view, viewer, unpaid, shop, modifiers, includeItemText, maxWidth, measureWidth, extra, rebind, unscaledTime, visuals, scrollDelta);
        for (int i = 0; i < activeBlocks.Count; i++)
        {
            var block = activeBlocks[i];
            if (block.Enabled) block.Write(blockContext, this);
        }
        HasProviders = blockContext.HasProviders;
        ScrollConsumed = blockContext.ScrollConsumed;

        if (written < rows.Count)
        {
            rows.RemoveRange(written, rows.Count - written);
            changed.RemoveRange(written, changed.Count - written);
            anyChange = true;
        }
        return anyChange;
    }

    private string originalName;
    private bool anyChange;
    internal ItemInfoEntry PrepareEntry(ItemInfoEntry entry)
    {
        if (entry.Presentation is Agriculture.AnimalAlleleRow alleles) entry = alleles.Display(entry, showAlleles);
        if (translate != null && entry.Presentation is Gameplay.MachineStatusRow status)
        {
            if (rebind || !entry.HasSameOutput(statusSource))
            {
                statusSource = entry;
                translatedStatus = status.Translate(entry, translate);
            }
            entry = translatedStatus;
        }
        return entry;
    }

    public void Add(ItemInfoEntry entry)
    {
        entry = PrepareEntry(entry);
        if (string.IsNullOrEmpty(entry.Text) && entry.Presentation == null) return;
        if (written == rows.Count)
        {
            rows.Add(entry);
            changed.Add(true);
            anyChange = true;
        }
        else
        {
            bool different = rebind || !rows[written].HasSameOutput(entry);
            changed[written] = different;
            if (different) { rows[written] = entry; anyChange = true; }
        }
        written++;
    }

    public static string TooltipText(ItemInfoEntry row)
    {
        if (row.Presentation is Presentation.ItemHintStyle style)
        {
            if (style == Presentation.ItemHintStyle.Nutrition) return "<color=#42a2aa> " + row.Text + "</color>";
            if (style == Presentation.ItemHintStyle.Signal) return "<color=#c07d7d><b>" + row.Text + "</b></color>";
            if (style == Presentation.ItemHintStyle.Instruction) return "<color=#429cbd><i>" + row.Text + "</i></color>";
            string color = style == Presentation.ItemHintStyle.Caution ? "#b8855a" : style == Presentation.ItemHintStyle.Stolen || style == Presentation.ItemHintStyle.Warning ? "#c07d7d" : style == Presentation.ItemHintStyle.Action ? "#429cbd" : style == Presentation.ItemHintStyle.Reward || style == Presentation.ItemHintStyle.Complete ? "#7a9d4a" :
                style == Presentation.ItemHintStyle.Progress ? "#42a2aa" : style == Presentation.ItemHintStyle.Recovery ? "#9d5c9d" : "#88948a";
            return "<color="+color+">"+(style == Presentation.ItemHintStyle.Reward ? "<b>"+row.Text+"</b>" : row.Text)+"</color>";
        }
        if (row.Presentation is Machines.ModuleAffixText module)
        {
            if (module == Machines.ModuleAffixText.Name) return "<color=#429cbd><b>" + row.Text + "</b></color>";
            string color = module == Machines.ModuleAffixText.Header ? "#008990" :
                module == Machines.ModuleAffixText.Bonus ? "#42a2aa" : module == Machines.ModuleAffixText.Penalty ? "#b8855a" :
                module == Machines.ModuleAffixText.Stuck ? "#c07d7d" : "#429cbd";
            return "<color=" + color + ">" + row.Text + "</color>";
        }
        return row.Text;
    }

    internal static void WriteTooltipRow(ItemInfoText writer, ItemInfoEntry row)
    {
        if (row.Presentation == Presentation.ItemHintStyle.Label)
            writer.Add(new ItemInfoEntry(row.Title + " " + row.Text));
        else if (row.Presentation == Presentation.ItemHintStyle.Durability && row.Gauge is { } gauge)
        {
            int filled = (int)System.Math.Clamp(10 * gauge.Value / gauge.Maximum, 0, 10);
            writer.Add(new ItemInfoEntry("<color=#42a2aa>" + row.Title + "[" + new string('=', filled)
                + new string(' ', 10 - filled) + "] " + row.Text + "</color>"));
        }
        else writer.Add(row);
    }

    internal string FormatText()
    {
        var writer = new ItemInfoText(View, TooltipText);
        foreach (var row in rows) WriteTooltipRow(writer, row);
        return writer.ToString();
    }
}
