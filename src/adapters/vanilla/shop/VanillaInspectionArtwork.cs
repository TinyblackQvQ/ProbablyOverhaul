using System.Collections.Generic;
using ProbablyOverhaul.Unity;
using UnityEngine;
using UnityEngine.UI;

namespace ProbablyOverhaul.Adapters.Vanilla;

internal static class VanillaInspectionArtwork
{
    internal static InspectionArtwork Read(InspectionUIManager source)
    {
        var root = (RectTransform)source.panel.transform;
        var corners = new Vector3[4];
        InspectionArtwork.Layer Layer(Transform t)
        {
            var image = t?.GetComponent<Image>() ?? t?.GetComponentInChildren<Image>(true);
            if (image == null) return default;
            image.rectTransform.GetWorldCorners(corners);
            var low = root.InverseTransformPoint(corners[0]); var high = root.InverseTransformPoint(corners[2]);
            return new InspectionArtwork.Layer { Sprite = image.sprite, Tint = image.color,
                Bounds = new Rect(low.x-root.rect.xMin,root.rect.yMax-high.y,high.x-low.x,high.y-low.y) };
        }
        ShopPanelArtwork Challenge()
        {
            if (!source.confrontPanel || !source.confrontTitleTMP) return null;
            var panel = (RectTransform)source.confrontPanel.transform;
            var bindings = new List<(string Key, Component View)> { ("title",source.confrontTitleTMP) };
            var toggles = new[] { source.toggle1,source.toggle2,source.toggle3,source.toggle4,source.toggle5 };
            for (int i = 0; i < toggles.Length; i++)
            {
                var t = toggles[i];
                if (!t || !t.targetGraphic || !t.graphic) return null;
                bindings.Add(("choice"+i,t)); bindings.Add(("face"+i,t.targetGraphic)); bindings.Add(("check"+i,t.graphic));
            }
            foreach (var b in panel.GetComponentsInChildren<Button>(true))
                for (int i = 0; i < b.onClick.GetPersistentEventCount(); i++)
                    if (b.onClick.GetPersistentMethodName(i) == nameof(InspectionUIManager.OnConfront))
                    {
                        bindings.Add(("submit",b));
                        return VanillaPanelArtwork.Read(panel,bindings.ToArray());
                    }
            return null;
        }
        var lens = source.magnifyingGlass.transform;
        var art = new InspectionArtwork { Confrontation = Challenge(), Size = root.rect.size, Paper = Layer(root), Close = Layer(root.Find("CloseButton")),
            Lens = Layer(lens), Mask = Layer(lens.Find("Mask")), Backing = Layer(source.blockerTray?.transform) };
        void Pair(string prefix,List<GameObject> normal,List<GameObject> large)
        {
            for (int i=0;i<System.Math.Min(normal.Count,large.Count);i++)
                art.Evidence.Add(new Resources.ResourceId("ps","inspection_layer",prefix+"/"+i),
                    (Layer(normal[i].transform),Layer(large[i].transform)));
        }
        if (source.cigaretteUISmall && source.cigaretteUILarge)
        {
            var normal=source.cigaretteUISmall; var large=source.cigaretteUILarge;
            Pair("cigarette/box",normal.boxes,large.boxes);
            Pair("cigarette/lettering",normal.letterings,large.letterings);
            Pair("cigarette/logo",normal.logos,large.logos);
            Pair("cigarette/seal",normal.seals,large.seals);
        }
        if (source.appHandUISmall && source.appHandUILarge)
        {
            var a=source.appHandUISmall; var b=source.appHandUILarge;
            void Capture(int material,string part,List<GameObject> normal,List<GameObject> large)
                => Pair("hand/"+material+"/"+part,normal,large);
            Capture(0,"body",a.steelHands,b.steelHands); Capture(0,"addon",a.steelAddons,b.steelAddons);
            Capture(0,"full",a.steelFullInterfaces,b.steelFullInterfaces); Capture(0,"symbol",a.steelSymbolInterfaces,b.steelSymbolInterfaces);
            Capture(1,"body",a.carbonHands,b.carbonHands); Capture(1,"addon",a.carbonAddons,b.carbonAddons);
            Capture(1,"full",a.carbonFullInterfaces,b.carbonFullInterfaces); Capture(1,"symbol",a.carbonSymbolInterfaces,b.carbonSymbolInterfaces);
            Capture(2,"body",a.goldHands,b.goldHands); Capture(2,"addon",a.goldAddons,b.goldAddons);
            Capture(2,"full",a.goldFullInterfaces,b.goldFullInterfaces); Capture(2,"symbol",a.goldSymbolInterfaces,b.goldSymbolInterfaces);
        }
        InspectionArtwork.Layer Template(Transform sourcePart, TMPro.TMP_Text field)
        {
            var rect=(RectTransform)sourcePart;
            rect.GetWorldCorners(corners);
            var low=root.InverseTransformPoint(corners[0]); var high=root.InverseTransformPoint(corners[2]);
            var bounds=new Rect(low.x-root.rect.xMin,root.rect.yMax-high.y,high.x-low.x,high.y-low.y);
            var rectSize=rect.rect.size;
            var template=VanillaPanelArtwork.Read(rect,("text",field));
            return new InspectionArtwork.Layer { DrawContent=(parent,text)=>
            {
                var parts=template.Build(parent);
                var face=parts[0];
                face.anchorMin=face.anchorMax=face.pivot=Vector2.up;
                face.anchoredPosition=new Vector2(bounds.x,-bounds.y);
                face.sizeDelta=rectSize;
                face.localScale=new Vector3(rectSize.x==0 ? 1 : bounds.width/rectSize.x,rectSize.y==0 ? 1 : bounds.height/rectSize.y,1);
                if (template.Slots.ContainsKey("text")) template.Slot(parts,"text").GetComponent<TMPro.TMP_Text>().text=text ?? "";
            }};
        }
        void Element(string id, Transform normal,Transform large,TMPro.TMP_Text smallText=null,TMPro.TMP_Text largeText=null)
        {
            if (normal && large) art.Evidence.Add(new Resources.ResourceId("ps","inspection_layer",id),
                (Template(normal,smallText),Template(large,largeText)));
        }
        if (source.stampUISmall && source.stampUILarge)
        {
            var a=source.stampUISmall; var b=source.stampUILarge;
            Element("stamp/paper",a.transform.Find("Card"),b.transform.Find("Card"));
            Element("stamp/image",a.transform.Find("Image"),b.transform.Find("Image"));
            Pair("stamp/seal",a.seals,b.seals); Pair("stamp/lettering",a.letterings,b.letterings);
            Pair("stamp/chip",a.chips,b.chips); Pair("stamp/logo",a.logos,b.logos);
            Element("stamp/amount",a.amount.transform,b.amount.transform,a.amount,b.amount);
        }
        if (source.injectorUISmall && source.injectorUILarge)
        {
            var a=source.injectorUISmall; var b=source.injectorUILarge;
            Element("injector/body",a.body.transform,b.body.transform);
            Pair("injector/color",a.color,b.color); Pair("injector/broken",a.broken,b.broken); Pair("injector/display",a.display,b.display);
            Element("injector/serial",a.serialTMP.transform,b.serialTMP.transform,a.serialTMP,b.serialTMP);
            Element("injector/model",a.modelTMP.transform,b.modelTMP.transform,a.modelTMP,b.modelTMP);
            Element("injector/company",a.companyTMP.transform,b.companyTMP.transform,a.companyTMP,b.companyTMP);
        }
        if (source.ribwichUISmall && source.ribwichUILarge)
        {
            var a=source.ribwichUISmall; var b=source.ribwichUILarge;
            Element("ribwich/bottom",a.transform.Find("Bottom_Bun"),b.transform.Find("Bottom_Bun"));
            Element("ribwich/meat",a.meatNormal.transform,b.meatNormal.transform);
            Element("ribwich/double",a.meatDouble.transform,b.meatDouble.transform);
            Pair("ribwich/wrap",a.wrap,b.wrap); Pair("ribwich/bun",a.topBun,b.topBun);
            Pair("ribwich/pickles",a.pickles,b.pickles); Pair("ribwich/brand",a.davreLogo,b.davreLogo);
            Pair("ribwich/logo",a.ribwichLogo,b.ribwichLogo);
            Element("ribwich/batch",a.barcode.transform,b.barcode.transform,a.barcodeTMP,b.barcodeTMP);
            Element("ribwich/facility",a.facility.transform,b.facility.transform,a.facilityTMP,b.facilityTMP);
        }
        if (source.fuelUISmall && source.fuelUILarge)
        {
            var a=source.fuelUISmall; var b=source.fuelUILarge;
            foreach (string group in new[]{"Color","Casing","Condition","Seal"})
            {
                var normal=a.transform.Find(group);
                if (!normal) continue;
                foreach(Transform part in normal)
                {
                    var path=group+"/"+part.name;
                    Element("fuel/"+path,part,b.transform.Find(path));
                }
            }
            Element("fuel/Serial",a.transform.Find("Serial"),b.transform.Find("Serial"),a.bottomSerial,b.bottomSerial);
        }
        if (source.insBerryUISmall && source.insBerryUILarge)
        {
            var a = source.insBerryUISmall; var b = source.insBerryUILarge;
            Element("berry/normal", a.normal?.transform, b.normal?.transform);
            Element("berry/under1", a.under1?.transform, b.under1?.transform);
            Element("berry/under2", a.under2?.transform, b.under2?.transform);
            Element("berry/over1", a.over1?.transform, b.over1?.transform);
            Element("berry/mold", a.mold?.transform, b.mold?.transform);
            Element("berry/small", a.small?.transform, b.small?.transform);
        }
        if (source.appraisalPanel && source.apprisalServiceInputField)
        {
            var field=source.apprisalServiceInputField;
            var controls=field.transform.parent.GetComponent<HorizontalLayoutGroup>();
            art.ArrangeEstimate=VanillaPanelArtwork.Horizontal(controls);
            var slots=new List<(string,Component)> {("controls",controls),("field",field),("viewport",field.textViewport),("value",field.textComponent)};
            if (field.placeholder) slots.Add(("placeholder",field.placeholder));
            foreach(var button in source.appraisalPanel.GetComponentsInChildren<Button>(true))
            {
                if (button.name == "buttonSend") slots.Add(("submit",button));
                else if (button.GetComponentInChildren<TMPro.TMP_Text>(true) is { } caption && TryReadEstimateStep(caption.text,out int step))
                {
                    art.EstimateSteps.Add(step);
                    slots.Add(("step"+step,button));
                }
            }
            art.EstimateForm=VanillaPanelArtwork.Read((RectTransform)source.appraisalPanel.transform,slots.ToArray());
        }
        return art;
    }

    internal static bool TryReadEstimateStep(string caption,out int step) =>
        int.TryParse(caption?.Replace('−','-'), System.Globalization.NumberStyles.Integer,
            System.Globalization.CultureInfo.InvariantCulture, out step);
}
