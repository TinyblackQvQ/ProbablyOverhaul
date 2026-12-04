using System;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Presentation;
using ProbablyOverhaul.Shop;
using TMPro;
using UnityEngine;
using static ProbablyOverhaul.Presentation.WindowUI;

namespace ProbablyOverhaul.Chemistry;

internal sealed partial class HeatingPlate
{
    private const int ControlWidth = 156, ScaleLeft = 8, ScaleWidth = ControlWidth - 2 * ScaleLeft;
    private static readonly Color32 CurrentColor = new(237,197,135,255), TargetColor = new(166,205,198,255),
        ScaleColor = new(152,146,152,255), ScreenColor = new(40,36,46,255);

    public override ItemWindowContent Build(IGameItem item) =>
        new ItemInventoryWindow(Panel,null,Texts.Get,controls => controls.SectionRow(Inventory(0), Inventory(1),
            new MachineSection(_ => mount => MountControls(mount,item), "control", inset:false)));

    private void MountControls(WindowMount mount, IGameItem item)
    {
        void Changes(WindowMount window, Action refresh)
        {
            item.Components.InformationChanged += refresh;
            window.OnClose(() => item.Components.InformationChanged -= refresh);
        }
        mount.SetSize(new Vector2(ControlWidth,72));
        var screen = Box(mount.Root,"Temperature display",0,0,ControlWidth,54);
        Image(screen, null, new Color32(31,29,35,255));
        Image(Box(screen,"Display face",1,1,ControlWidth-2,52), null, ScreenColor);
        Image(Box(screen,"Readout separator",76,6,1,23), null, new Color32(79,74,81,255));

        TMP_Text Readout(string field, int x, Color color)
        {
            var heading = PlateLabel(mount,screen,field+" heading",x,3,71,10,6,mount.Skin.BodyText);
            Texts.Caption(field).Watch(mount, text => heading.text = text);
            // Reserve the space up to the ruler. At size 12 the Chinese font's line height exceeds 17.
            var reading = PlateLabel(mount,screen,field+" reading",x,12,54,22,12,color);
            reading.enableAutoSizing = false;
            reading.overflowMode = TextOverflowModes.Overflow;
            reading.richText = true;
            return reading;
        }
        var current = Readout("current",6,CurrentColor);
        var target = Readout("target",82,TargetColor);
        var scale = Box(screen,"Temperature scale",ScaleLeft,36,ScaleWidth,15);
        Image(Box(scale,"Axis",0,0,ScaleWidth,1),null,new Color32(89,84,90,255));
        var basicTicks = ScaleTicks(mount,scale,BasicTarget);
        var upgradedTicks = ScaleTicks(mount,scale,UpgradedTarget);
        var currentMark = Box(scale,"Container marker",0,-2,2,4);
        Image(currentMark,null,CurrentColor);
        var targetMark = Box(scale,"Target marker",0,2,2,3);
        Image(targetMark,null,TargetColor);
        static void Move(RectTransform mark, double value, int maximum) =>
            mark.anchoredPosition = new Vector2(Mathf.Round(ScaleWidth * Mathf.Clamp01((float)(value / maximum))) - 1, mark.anchoredPosition.y);
        var steps = mount.Child("Target adjustments");
        steps.Place(ControlWidth-19,4);
        void Step(string name, string symbol, int row, int delta)
        {
            var cell = steps.Child(name);
            cell.Place(0,row*12);
            RepeatButton(symbol, () => SetTarget(Math.Clamp(Target+delta,0,MaximumTarget)),
                new WindowValue<bool>(() => CanAdjustTarget && (delta < 0 ? Target > 0 : Target < MaximumTarget),Changes),
                15,11)(cell);
        }
        Step("Raise target","+",0,5);
        Step("Lower target","−",1,-5);
        new WindowValue<bool>(() => CanAdjustTarget,Changes).Watch(mount,steps.Root.gameObject.SetActive);
        new WindowValue<int>(() => MaximumTarget,Changes).Watch(mount,maximum =>
        {
            basicTicks.gameObject.SetActive(maximum == BasicTarget);
            upgradedTicks.gameObject.SetActive(maximum == UpgradedTarget);
        });
        // Maximum can change independently of either reading, so include it in each marker binding.
        new WindowValue<(double? actual,int maximum)>(() => (BottleTemperature,MaximumTarget),Changes).Watch(mount, sample =>
        {
            currentMark.gameObject.SetActive(sample.actual.HasValue);
            if (sample.actual.HasValue) Move(currentMark,sample.actual.Value,sample.maximum);
        });
        new WindowValue<int?>(() => BottleTemperature is double t ? (int)t : null,Changes).Watch(mount, degrees =>
            current.text = degrees.HasValue ? Degrees(degrees.Value) : "—");
        new WindowValue<(int degrees,int maximum)>(() => (Target,MaximumTarget),Changes).Watch(mount, setting =>
        {
            target.text = Degrees(setting.degrees);
            Move(targetMark,setting.degrees,setting.maximum);
        });
        ModeButton(HeatingMode.Off,"off",0);
        ModeButton(HeatingMode.Low,"low",1);
        ModeButton(HeatingMode.High,"high",2);
        void ModeButton(HeatingMode mode, string field, int column)
        {
            const int width = (ControlWidth-4)/3;
            var area = mount.Child(field+" mode");
            area.Place(column*(width+2),57);
            IconButton(artwork =>
            {
                artwork.SetSize(new Vector2(width,15));
                var skin = artwork.Skin;
                var indicator = Box(artwork.Root,"Mode lamp",4,4,7,7);
                Image(indicator,skin.IndicatorFrame,Color.white);
                var lamp = Image(Box(indicator,"Light",1,1,5,5),skin.IndicatorOff,Color.white);
                var label = PlateLabel(artwork,artwork.Root,"Mode name",13,0,width-15,15,6,skin.ButtonText,TextAlignmentOptions.Center);
                Texts.Caption(field).Watch(artwork,text => label.text = text);
                new WindowValue<bool>(() => Mode == mode,Changes).Watch(artwork,on =>
                    lamp.sprite = on ? skin.IndicatorOn : skin.IndicatorOff);
            },() => SetMode(mode),width,15)(area);
        }
    }

    private static string Degrees(int value) => value + "<size=55%> °C</size>";
    private static TMP_Text PlateLabel(WindowMount mount, RectTransform parent, string name, int x, int y,
        int width, int height, float size, Color color, TextAlignmentOptions align = TextAlignmentOptions.Left)
    {
        var text = Label(Box(parent,name,x,y,width,height),mount.Font,size,align);
        text.color = color;
        text.enableWordWrapping = false;
        text.overflowMode = TextOverflowModes.Ellipsis;
        return text;
    }

    private static RectTransform ScaleTicks(WindowMount mount, RectTransform scale, int maximum)
    {
        var ticks = Box(scale,"Range "+maximum,0,0,ScaleWidth,14);
        for (int degrees = 0; degrees < maximum; degrees += 10) Tick(degrees, degrees % 20 == 0);
        Tick(maximum,true);
        return ticks;

        void Tick(int degrees, bool major)
        {
            int x = Mathf.RoundToInt(ScaleWidth * (float)degrees / maximum);
            Image(Box(ticks,"Tick",x,1,1,major ? 3 : 2),null,major ? ScaleColor : new Color32(95,90,96,255));
            if (major) PlateLabel(mount,ticks,"Scale label",x-9,4,18,9,5,ScaleColor,TextAlignmentOptions.Center).text = degrees.ToString();
        }
    }
}
