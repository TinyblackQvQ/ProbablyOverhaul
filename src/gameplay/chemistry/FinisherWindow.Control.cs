using System;
using System.Linq;
using ProbablyOverhaul.Presentation;
using ProbablyOverhaul.Shop;
using TMPro;
using UnityEngine;
using static ProbablyOverhaul.Presentation.WindowUI;

namespace ProbablyOverhaul.Chemistry;

internal sealed partial class FinisherWindow
{
    internal WindowCaption ProduceCaption { get; }
    internal WindowValue<float> RequestedAmount { get; }

    internal void ChooseQuantity(float requested)
    {
        int next = preview.Count == 0 ? 0 : Math.Clamp((int)requested, 1, preview.Count);
        if (amount == next) return;
        amount = next;
        quantity.Raise();
    }

    internal void ProduceRequested()
    {
        if (amount > 0) machine.TryFinishBatch(amount);
    }

    private void ControlPanel(WindowMount mount)
    {
        // Native machine controls are sized in canvas pixels. Keep the lower controls on the bottom edge
        // when another section (or a longer translated header) makes the shared frame taller.
        var socket = Image(Box(mount.Root,"Product socket",0,0,16,16),null,new Color32(40,38,44,255));
        Place(mount,"Product icon",1,1,controls.ItemIcon(new WindowValue<ShopSpriteReference>(() => selected?.Sprite,selection.Listen),14,14));
        var title = LabelAt(mount,"Product",19,0,1,10,6,TextAlignmentOptions.TopLeft);
        title.enableWordWrapping = true;
        var categoriesLabel = LabelAt(mount,"Categories",19,10,1,10,5.5f,TextAlignmentOptions.TopLeft,rich:true);
        categoriesLabel.enableWordWrapping = true;
        var status = LabelAt(mount,"Status",0,0,1,10,5,TextAlignmentOptions.MidlineRight);
        var indicator = Image(Box(mount.Root,"Status lamp",0,0,8,8),mount.Skin.IndicatorFrame,Color.white);
        var lamp = Image(Box(indicator.rectTransform,"Light",1.5f,1.5f,5,5),mount.Skin.IndicatorOff,Color.white);
        var rule = Image(Box(mount.Root,"Separator",0,0,1,1),null,mount.Skin.FillColor);
        var heading = LabelAt(mount,"Expected product",0,0,1,10,6);
        var purity = LabelAt(mount,"Purity",0,0,1,10,5.5f,rich:true);
        var value = LabelAt(mount,"Value",0,0,1,10,5.5f,rich:true);
        purity.color = value.color = status.color = Muted;

        var enabled = new WindowValue<bool>(() => preview.Count > 0,data.Listen);
        var matchEnabled = new WindowValue<bool>(() => canMatch,data.Listen);
        var sliderEnabled = new WindowValue<bool>(() => preview.Count > 1,data.Listen);
        var scale = new WindowValue<WindowSliderScale>(() => preview.Count > 1
            ? new WindowSliderScale(1,preview.Count,1) : new WindowSliderScale(0,1,1),data.Listen);
        WindowMount bottom = null;
        var slider = mount.Child("Output quantity");
        TMP_Text count = null;
        bool ready = false;
        bottom = mount.Child("Output actions", _ => Arrange());
        Row(2,
            Button(text.Caption("match"),() => { if (machine.AutoMatch()) reveal.Raise(); },matchEnabled,fontSize:5.75f),
            Button(text.Caption("produce_all"),() => machine.TryFinishBatch(),enabled,fontSize:5.75f),
            Button(ProduceCaption,ProduceRequested,enabled,fontSize:5.75f))(bottom);
        const int thumbArea = 16, sliderWidth = ControlWidth - 29;
        Place(slider,"Slider",0,0,Slider(scale,RequestedAmount,ChooseQuantity,sliderWidth,sliderEnabled,hitHeight:thumbArea));
        count = LabelAt(slider,"Selected quantity",sliderWidth,0,29,thumbArea,5.5f,TextAlignmentOptions.Center);
        slider.SetSize(new Vector2(ControlWidth,thumbArea));

        static void Rect(RectTransform rect, float x, float y, float width, float height)
        {
            rect.anchoredPosition = new Vector2(x,-y);
            rect.sizeDelta = new Vector2(width,height);
        }
        static void FromBottom(WindowMount child, float above)
        {
            var rect = child.Root;
            rect.anchorMin = rect.anchorMax = Vector2.zero;
            rect.anchoredPosition = new Vector2(0,above + child.Size.y);
        }
        void Arrange()
        {
            if (!ready) return;
            float width = Mathf.Max(ControlWidth,bottom.Size.x);
            float statusWidth = Mathf.Min(width*.43f,Mathf.Ceil(status.preferredWidth));
            Rect(status.rectTransform,width-10-statusWidth,0,statusWidth,9);
            Rect(indicator.rectTransform,width-8,0,8,8);
            float titleWidth = width-31-statusWidth;
            float titleHeight = Mathf.Max(9, Mathf.Ceil(title.GetPreferredValues(title.text,titleWidth,Mathf.Infinity).y));
            Rect(title.rectTransform,19,0,titleWidth,titleHeight);
            float tagsWidth = width-19;
            float tagsHeight = string.IsNullOrEmpty(categoriesLabel.text) ? 0 :
                Mathf.Ceil(categoriesLabel.GetPreferredValues(categoriesLabel.text,tagsWidth,Mathf.Infinity).y);
            Rect(categoriesLabel.rectTransform,19,titleHeight,tagsWidth,tagsHeight);
            float y = Mathf.Max(16,titleHeight+tagsHeight)+4;
            Rect(rule.rectTransform,0,y,width,1);
            Rect(heading.rectTransform,0,y+3,width,11);
            float purityHeight = Mathf.Max(10, Mathf.Ceil(purity.GetPreferredValues(purity.text,width,Mathf.Infinity).y));
            float valueHeight = Mathf.Max(10, Mathf.Ceil(value.GetPreferredValues(value.text,width,Mathf.Infinity).y));
            Rect(purity.rectTransform,0,y+15,width,purityHeight);
            Rect(value.rectTransform,0,y+15+purityHeight,width,valueHeight);
            Rect(count.rectTransform,sliderWidth,0,width-sliderWidth,thumbArea);
            FromBottom(slider,bottom.Size.y+2);
            FromBottom(bottom,0);
            mount.SetSize(new Vector2(width, y+15+purityHeight+valueHeight+3+thumbArea+2+bottom.Size.y));
        }
        purity.enableWordWrapping = value.enableWordWrapping = true;
        void Product()
        {
            title.text = selected?.Name.Value ?? text.Get("no_target");
            socket.enabled = selected != null;
            categoriesLabel.text = selected == null ? "" : string.Join(" ",machine.ProductDefinition(selected).Categories
                .Where(c => c.ShowInTooltip).Select(c => $"<nobr><color={c.TooltipColor}>[<noparse>{c.DisplayName}</noparse>]</color></nobr>"));
        }
        void State()
        {
            status.text = preview.StatusText ?? text.Get(preview.Status);
            lamp.sprite = preview.Count > 0 ? mount.Skin.IndicatorOn : mount.Skin.IndicatorOff;
            heading.text = text.Get("preview");
            string detail = "—";
            if (preview.HasUnit)
            {
                var culture = text["purity"].Culture;
                detail = "<color=#CFDEC7>"+preview.GradeName+"</color>  <color=#E4E3D4>"+preview.PurityPercent.ToString("0.##",culture)+"%</color>";
                if (preview.PurityReduction > 0)
                    detail += "  <color=#F0A097>(-"+preview.PurityReduction.ToString("0.##",culture)+"%)</color>";
            }
            purity.text = text.Get("purity")+"  "+detail;
        }
        void Quantity()
        {
            count.text = amount+" / "+preview.Count;
            string unit = preview.HasUnit ? Money(preview.UnitValue) : "—";
            string total = preview.HasUnit ? Money(preview.TotalFor(amount)) : "—";
            string next = text.Get("unit_value")+"  <color=#E4E3D4>"+unit+"</color>  ("+text["total_value"].Format(total)+")";
            if (value.text == next) return;
            value.text = next;
            float actualWidth = value.rectTransform.rect.width;
            if (ready && actualWidth > 1 && value.rectTransform.rect.height !=
                Mathf.Max(10,Mathf.Ceil(value.GetPreferredValues(next,actualWidth,Mathf.Infinity).y))) Arrange();
        }
        void DrawAll()
        {
            Product(); State(); Quantity(); Arrange();
        }
        selection.Listen(mount,Product);
        data.Listen(mount,() => { State(); Arrange(); });
        quantity.Listen(mount,Quantity);
        mount.Lifetime.LanguageChanged?.Invoke(mount,DrawAll);
        ready = true;
        DrawAll();
    }
}
