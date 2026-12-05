using ProbablyOverhaul.Resources;
using UnityEngine;

namespace ProbablyOverhaul.Shop;

/// <summary>Canonical sprite resource IDs used by the shop presentation and overridable via <see cref="ProbablyOverhaul.Content.BuiltInFlows.Assets"/>.</summary>
public static class ShopArtwork
{
    public static readonly ResourceId WantedBulletinPaper = Sprite("wanted_bulletin/paper");
    public static readonly ResourceId SecurityLeadPortrait = Sprite("portraits/security_lead");
    public static readonly ResourceId SecurityPartnerPortrait = Sprite("portraits/security_partner");

    private static ResourceId Sprite(string id) => new(ResourceId.VanillaSource, "sprite", id);

    public static ResourceId DestinationPreview(ResourceId destinationId) =>
        new(destinationId.Source, "sprite", "transit/" + destinationId.Id);

    public static ResourceId DestinationBackdrop(ResourceId destinationId) =>
        new(destinationId.Source, "sprite", "stage/" + destinationId.Id);

    public static ResourceId DocumentPage(ResourceId pageSet, int pageIndex = -1, string locale = null)
    {
        string path = "document/" + pageSet.Id;
        if (pageIndex >= 0) path += "/page_" + pageIndex;
        if (!string.IsNullOrEmpty(locale)) path += "/" + locale;
        return new ResourceId(pageSet.Source, "sprite", path);
    }

    internal static Sprite ResolveDocumentSprite(AssetCatalog assets, ItemDocumentWindow document, int pageIndex, string locale)
    {
        if (assets == null || document == null) return null;
        if (document.ResolvePageSprite?.Invoke(pageIndex, locale) is { } explicitId &&
            TryRegisteredSprite(assets, explicitId, out var explicitSprite))
            return explicitSprite;

        var pageSet = document.PageSet;
        if (!string.IsNullOrEmpty(locale))
        {
            if (pageIndex >= 0 && TryRegisteredSprite(assets, DocumentPage(pageSet, pageIndex, locale), out var localizedPage))
                return localizedPage;
            if (pageIndex <= 0 && TryRegisteredSprite(assets, DocumentPage(pageSet, -1, locale), out var localizedDoc))
                return localizedDoc;
        }
        if (pageIndex >= 0 && TryRegisteredSprite(assets, DocumentPage(pageSet, pageIndex), out var pageSprite))
            return pageSprite;
        if (pageIndex <= 0 && TryRegisteredSprite(assets, DocumentPage(pageSet), out var docSprite))
            return docSprite;
        return null;
    }

    private static bool TryRegisteredSprite(AssetCatalog assets, ResourceId id, out Sprite sprite)
    {
        sprite = id.Kind == "sprite" ? assets.GetSprite(id) : null;
        return sprite != null;
    }
}
