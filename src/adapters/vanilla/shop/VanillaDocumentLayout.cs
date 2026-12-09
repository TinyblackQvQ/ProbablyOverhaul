using System;
using System.Collections.Generic;
using System.Linq;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Unity;
using UnityEngine;
using UnityEngine.UI;

namespace ProbablyOverhaul.Adapters.Vanilla;

internal static class VanillaDocumentLayout
{
    internal static Dictionary<ResourceId, DocumentLayout> Read(PaperUIManager paper, HandnoteUIManager handnotes, MultiPageUIManager books, WaterStripUIManager strip, RepublicLogoUIManager logo)
    {
        var layouts = new Dictionary<ResourceId, DocumentLayout>();
        DocumentLayout Add(string id, GameObject panel)
        {
            if (panel == null) return null;
            var layout = new DocumentLayout { Panel = panel };
            if (panel.TryGetComponent<Image>(out var rootImage))
            {
                layout.Paper = rootImage;
                layout.Background = rootImage.sprite;
            }
            layout.Drag = panel.GetComponentsInChildren<UIDragHandler>(true).Select(drag => {
                if (drag.ignoreTransparent && drag.TryGetComponent<Image>(out var image) && image.sprite != null && image.sprite.texture.isReadable)
                    image.alphaHitTestMinimumThreshold = .05f;
                return (drag.gameObject, drag.ignoreClamp);
            }).ToArray();
            layout.Close = panel.GetComponentsInChildren<Button>(true).Where(b =>
                Enumerable.Range(0, b.onClick.GetPersistentEventCount()).Any(i => b.onClick.GetPersistentMethodName(i).StartsWith("Close", StringComparison.Ordinal))).ToArray();
            layouts.Add(new ResourceId(ResourceId.VanillaSource, "document", id), layout);
            return layout;
        }
        if (handnotes != null && Add("handnote", handnotes.panel) is { } written)
        { written.Title = handnotes.title; written.Body = handnotes.body; written.Signature = handnotes.sign; }
        if (paper != null)
        {
            Add("mentor_contract", paper.contractPanel); Add("deed", paper.deedPanel); Add("card_rev", paper.cardRev); Add("joe_card", paper.JoeWildBusinessCard);
            Add("stamp_guide", paper.foodStampGuidePanel); Add("injector_guide", paper.injectorGuidePanel);
            Add("aug_id_guide", paper.augIdGuide);
            Add("lottery_info", paper.lotteryInfo);
            Add("cigarette_guide", paper.cigaretteGuidePanel); Add("cigarette_color", paper.cigaretteColorPanel);
            Add("card_brewer", paper.cardBrewer); Add("card_chem", paper.cardChem);
            Add("card_pharma", paper.cardPharma); Add("card_mining", paper.cardMining);
            if (Add("slip", paper.generalSlipPanel) is { } slip)
            { slip.Title = paper.generalSlipTitle; slip.Body = paper.generalSlipBody; }
            if (Add("note", paper.panel) is { } note)
            { note.Title = paper.title; note.Body = paper.body; note.Signature = paper.signature; note.Paper = paper.panelImage; note.Background = paper.paperBack1; }
        }
        if (logo != null && Add("logo_checker", logo.panel) is { } checker)
        { checker.Opacity = logo.slider; checker.Logo = logo.image; }
        if (strip != null && Add("water_test_result", strip.panel) is { } test)
        {
            test.Tested = strip.testedTMP; test.Purity = strip.purityTMP; test.Label = strip.labelTMP; test.Quality = strip.qualityStrip;
            test.Match = strip.matchButton; test.Confront = strip.confrontButton;
        }
        foreach (var (id, index) in new[] { ("ingot_book", 5), ("water_guide", 1), ("wine_book", 7), ("hydroponic_guide", 2), ("hand_guide", 6), ("fuel_guide", 0), ("ribwich_guide", 4), ("chemistry_guide", 3), ("chemistry_guide_adv", 8) })
        {
            if (books == null || index >= books.books.Count || Add(id, books.panel) is not { } book) continue;
            book.Books = books.books; book.Book = books.books[index]; book.Left = books.buttonLeft.GetComponent<Button>();
            book.Right = books.buttonRight.GetComponent<Button>(); book.Page = books.pageNumberText;
            var bookRoot = book.Book.transform;
            var pages = new (Image, Sprite)[bookRoot.childCount];
            for (int i = 0; i < pages.Length; i++)
                if (bookRoot.GetChild(i).TryGetComponent<Image>(out var pageImg))
                    pages[i] = (pageImg, pageImg.sprite);
            book.PageBackgrounds = pages;
        }
        return layouts;
    }

    internal static ShopPanelArtwork ReadPageHost(MultiPageUIManager books)
    {
        if (books == null || books.panel == null) return null;
        var skipped = new HashSet<Transform>();
        RectTransform hostBook = null;
        if (books.books != null)
        {
            foreach (var entry in books.books)
            {
                if (entry == null) continue;
                if (hostBook == null) hostBook = entry.transform as RectTransform;
                else skipped.Add(entry.transform);
            }
        }
        var art = VanillaPanelArtwork.ReadSheet((RectTransform)books.panel.transform, hostBook, skipped,
            ("book", hostBook),
            ("left", books.buttonLeft != null ? books.buttonLeft.transform : null),
            ("right", books.buttonRight != null ? books.buttonRight.transform : null),
            ("page", books.pageNumberText));
        if (art.Slots.TryGetValue("book", out int bookIdx))
        {
            art.Layers[bookIdx].Visible = true;
            art.Layers[bookIdx].Image = null;
        }
        return art;
    }
}
