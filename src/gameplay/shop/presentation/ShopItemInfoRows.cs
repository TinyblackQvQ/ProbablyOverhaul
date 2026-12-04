using System.Collections.Generic;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Rendering;

namespace ProbablyOverhaul.Unity;

/// <summary>Visible rows for one item, with bounded refresh for providers whose output changes without a notification.</summary>
internal sealed class ShopItemInfoRows : IItemInfoWriter, I18n.ILanguageRoot
{
    private readonly List<ItemInfoEntry> rows = new();
    private readonly List<bool> changed = new();
    private int written;
    private int readVersion, holderVersion, holderInformationVersion, itemCategoryVersion, baseCategoryVersion;
    private bool showAlleles, lastUnpaid;
    private float nextProviderRead;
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
    private bool languageChanged;
    void I18n.ILanguageRoot.OnLanguageChanged(I18n.LanguageChange _) => InvalidateLanguage();
    internal void InvalidateLanguage()
    {
        languageChanged = true;
        scans = null;
        currentScan = null;
    }

    private void AddEstimatedValue(IGameItem item, ShopViewResources visuals, float now)
    {
        long unit = item.UnitValue;
        int version = item.Components.InformationVersion;
        if (rebind || version != quoteVersion || unit != itemValue ||
            now >= quoteReadTime && item.TryGet<Trading.ITradeContents>(out _))
        {
            var (value, basis) = Trading.TradeValue.Estimate(item);
            if (rebind || value != quotedValue || basis != baseValue)
                quoteLine = value == 0 ? null : "<color=#42A28B>" + visuals.EstimatedValue(value, basis) + "</color>";
            quotedValue = value; baseValue = basis; itemValue = unit; quoteVersion = version;
            quoteReadTime = now + .25f;
        }
        if (quoteLine != null) Add(new ItemInfoEntry(quoteLine));
    }
    private static string Styled(ref string previous, ref string cached, string value, string before, string after)
    {
        if (previous != value) { previous = value; cached = before + value + after; }
        return cached;
    }
    internal bool HasProviders { get; private set; }
    internal IGameItem SelectedItem { get; private set; }
    internal ItemInfoView View { get; private set; }
    internal int Count => rows.Count;
    internal ItemInfoEntry this[int index] => rows[index];
    internal bool RowChanged(int index) => changed[index];

    internal bool Read(IGameItem item, ItemInfoView view, bool force = false, bool includeItemText = false, ShopViewResources visuals = null, bool unpaid = false, float unscaledTime = 0, ItemPossession viewer = null, ItemInfo extra = default, int extraVersion = 0)
    {
        if (item?.Lifecycle != ItemLifecycle.Alive) item = null;
        bool extraChanged = lastExtraVersion != extraVersion || (extraVersion == 0 && !extra.IsEmpty && rows.Count == 0);
        rebind = force || languageChanged || !ReferenceEquals(item, SelectedItem) || View != view || extraChanged;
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
            // Only the currently hovered item is polled, at most four times per second while unchanged.
            if (!rebind && readVersion == version && holderVersion == holder && holderInformationVersion == holderInformation && lastUnpaid == unpaid &&
                scanned == showAlleles && itemCategoryVersion == categories && baseCategoryVersion == definition &&
                unscaledTime < nextProviderRead) return false;
            readVersion = version;
            holderVersion = holder;
            holderInformationVersion = holderInformation;
            itemCategoryVersion = categories;
            baseCategoryVersion = definition;
            lastUnpaid = unpaid;
            nextProviderRead = unscaledTime + .25f;
        }
        else if (!rebind && item == null && rows.Count == 0) return false;
        lastExtraVersion = extraVersion;
        showAlleles = scanned;
        translate = visuals?.UiText;
        SelectedItem = item;
        View = view;
        written = 0;
        anyChange = rebind;
        if (includeItemText && item != null)
        {
            string name = item.DisplayName;
            if (!string.IsNullOrEmpty(item.CustomName))
            {
                string original = item.Definition.NameSource?.Invoke(item) ?? item.Definition.DefaultName;
                if (rebind || plainTitle != name || original != originalName)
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
            if (unpaid && visuals?.UnownedHint != null)
            {
                if (rebind || unownedLine == null) unownedLine = "<color=#C07D7D>" + visuals.UnownedHint() + "</color>";
                Add(new ItemInfoEntry(unownedLine));
            }
            Add(new ItemInfoEntry(title));
            if (item.TryGet<Trading.IItemManufacturer>(out var maker))
            {
                if (rebind || maker.Name.Value != makerName || maker.DisplayColor != makerColor)
                {
                    makerName=maker.Name.Value; makerColor=maker.DisplayColor;
                    makerLine="<u><color="+makerColor+">"+makerName+"</color></u>";
                }
                Add(new ItemInfoEntry(makerLine));
            }
            if (visuals != null)
            {
                if (Shop.InventoryOrganization.IsPinned(item) && visuals.PinnedHint != null)
                {
                    if (rebind || pinnedLine == null) pinnedLine = "<color=#dba873>" + visuals.PinnedHint() + "</color>";
                    Add(new ItemInfoEntry(pinnedLine));
                }
                var categories = item.Categories;
                if (rebind || categoryVersion != categories.Revision || definitionVersion != item.Definition.CategoryRevision)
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
                if (categoryLine?.Length > 0) Add(new ItemInfoEntry(categoryLine));
                if (visuals.EstimatedValue != null) AddEstimatedValue(item, visuals, unscaledTime);
                if (quoteLine != null && visuals.BoughtAt != null && item.TryGet<Trading.IItemAcquisition>(out var receipt) && receipt.LastPurchasePrice is > 0)
                {
                    if (rebind || boughtPrice != receipt.LastPurchasePrice)
                    {
                        boughtPrice=receipt.LastPurchasePrice;
                        boughtLine="<color=#42a28b>"+visuals.BoughtAt(boughtPrice.Value)+"</color>";
                    }
                    Add(new ItemInfoEntry(boughtLine));
                }
            }
        }
        HasProviders = item != null && ItemInformation.TryWrite(item, view, this);
        if (showAlleles && item != null && item.TryGet<Agriculture.IPlantGeneHost>(out var genome))
        {
            if (rebind || currentScan == null)
                currentScan = (scans ??= new()).GetValue(item, static _ => new PlantScanText());
            Add(currentScan.Read(genome, item, visuals?.Translate));
        }
        else currentScan = null;
        if (includeItemText && item?.Description is { Length: > 0 } description)
            Add(new ItemInfoEntry(Styled(ref plainDescription, ref this.description, description, "<color=#C4C4B0>", "</color>")));
        if (includeItemText && item != null && item.TryGet<Gameplay.IItemFlavorText>(out var note) && note.Text is { Length: > 0 } text)
            Add(new ItemInfoEntry(Styled(ref plainFlavor, ref flavor, text, "<i><color=#88948A> ", "</color></i>")));
        if (!extra.IsEmpty) extra.Write(view, this);
        if (includeItemText && visuals?.OpenItemHint != null && item != null && Shop.ItemWindows.CanOpen(item))
        {
            if (item.TryGet<Shop.IItemWindowHint>(out var action)) Add(action.Hint);
            else
            {
                if (rebind || openHint == null) openHint = visuals.OpenItemHint();
                Add(new ItemInfoEntry(openHint,null,Presentation.ItemHintStyle.Action));
            }
        }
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
    public void Add(ItemInfoEntry entry)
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

    internal static string TooltipText(ItemInfoEntry row)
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
