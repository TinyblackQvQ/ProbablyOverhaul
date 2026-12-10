using System;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Unity.Visuals;
using UnityEngine;

namespace ProbablyOverhaul.Chemistry;

public sealed class BottleAppearance : ItemComponent, IRenderState
{
    private readonly int capacity;
    private readonly Func<long, int> levelSelector;
    private ILiquidContainer liquid;
    private ILiquidCapacity capacitySource;
    private IToggleableLiquidCapacity toggleableCapacity;
    public int Level { get; private set; }
    public int Rgb { get; private set; }
    public int Palette { get; private set; }
    public event Action Changed;
    public BottleAppearance(int capacity, Func<long, int> levelSelector = null)
    {
        if (capacity <= 0) throw new ArgumentOutOfRangeException(nameof(capacity));
        this.capacity = capacity;
        this.levelSelector = levelSelector;
    }

    protected override void OnCreated()
    {
        liquid = Owner.Get<ILiquidContainer>();
        Owner.TryGet<ILiquidCapacity>(out capacitySource);
        if (capacitySource is IToggleableLiquidCapacity toggle)
        {
            toggleableCapacity = toggle;
            toggleableCapacity.CapacityChanged += OnCapacityChanged;
        }
        liquid.Changed += Update;
        Update(liquid);
    }
    protected override void OnDestroyed()
    {
        if (toggleableCapacity != null) toggleableCapacity.CapacityChanged -= OnCapacityChanged;
        if (liquid != null) liquid.Changed -= Update;
    }
    private void OnCapacityChanged(int previous, int next) { if (liquid != null) Update(liquid); }

    private void Update(ILiquidContainer container)
    {
        var sample = container.Contents;
        int effectiveCapacity = Math.Max(1, capacitySource?.Microlitres ?? capacity);
        long pct = sample.Volume * 100 / effectiveCapacity;
        int level = levelSelector?.Invoke(pct) ?? (pct switch { 0 => 0, <= 15 => 1, <= 35 => 2, <= 65 => 3, <= 90 => 4, _ => 5 });
        double r = 0, g = 0, b = 0, sum = 0;
        for (int i = 0; level != 0 && i < sample.Catalog.Count; i++)
        {
            var chemical = sample.Catalog.GetAt(i);
            double weight = (double)sample.GetAmount(chemical) * chemical.ColorWeight;
            int color = chemical.ColorRgb;
            r += (color >> 16) * weight;
            g += ((color >> 8) & 255) * weight;
            b += (color & 255) * weight;
            sum += weight;
        }
        int rgb = sum == 0 ? 0 : ((int)Math.Round(r / sum) << 16) | ((int)Math.Round(g / sum) << 8) | (int)Math.Round(b / sum);
        if (Level == level && Rgb == rgb) return;
        Level = level; Rgb = rgb;
        int red = rgb >> 16, green = (rgb >> 8) & 255, blue = rgb & 255;
        int max = Math.Max(red, Math.Max(green, blue)), min = Math.Min(red, Math.Min(green, blue));
        int span = max - min;
        Palette = 2;
        if (rgb == 0xffffff) Palette = 0;
        else if (max >= 64 && span * 4 >= max)
        {
            double hue = max == red ? 60d * (green - blue) / span : max == green ? 120 + 60d * (blue - red) / span : 240 + 60d * (red - green) / span;
            if (hue < 0) hue += 360;
            Palette = hue is >= 170 and <= 260 ? 0 : hue <= 60 || hue >= 330 ? 1 : 2;
        }
        Changed?.Invoke();
    }
}

public sealed class BottleLayers : IRenderable
{
    private static readonly string[] Levels = { "", "10", "25", "50", "75", "100" };
    private static readonly string[] Palettes = { "blue", "red", "dark" };
    private readonly ISpriteLayerSource source;
    private readonly ResourceId[,] ids = new ResourceId[3, 6];
    private readonly bool highlight, dropper;
    private readonly RenderLayerContent?[,] frames = new RenderLayerContent?[3, 6];

    private BottleLayers(ISpriteLayerSource source, string spriteSource, string atlas, string shape, bool dropper, bool highlight)
    {
        this.source = source; this.dropper = dropper; this.highlight = highlight;
        for (int palette = 0; palette < (highlight ? 1 : Palettes.Length); palette++)
            for (int level = 1; level <= (dropper ? 1 : 5); level++)
            {
                var name = shape + "_" + (highlight ? "hl" : Palettes[palette]) + (dropper ? "" : "_" + Levels[level]);
                var id = new ResourceId(spriteSource, "sprite", atlas + "/" + name);
                ids[palette, level] = id;
                source.Prepare(id);
            }
    }

    public static IRenderAssets Create(ISpriteLayerSource source, string atlas, string shape, bool dropper, string spriteSource = ResourceId.VanillaSource)
    {
        var art = new ItemVisualBuilder();
        Add("liquid", false);
        if (!dropper) Add("reflection", true);
        return art.Build();
        void Add(string name, bool shine)
        {
            art.AddLayer(name, new BottleLayers(source, spriteSource ?? ResourceId.VanillaSource, atlas, shape, dropper, shine));
            art.Layer(name).BindState(item => item.Get<BottleAppearance>());
        }
    }

    public RenderLayerContent Resolve(IGameItem item, IRenderState state)
    {
        var fill = (BottleAppearance)state;
        if (fill.Level == 0) return default;
        int palette = highlight ? 0 : fill.Palette, level = dropper ? 1 : fill.Level;
        var frame = frames[palette, level];
        if (!frame.HasValue)
        {
            frame = source.GetLayer(ids[palette, level]);
            frames[palette, level] = frame;
        }
        int c = fill.Rgb;
        return highlight ? frame.Value : frame.Value.WithTint(new Color32((byte)(c >> 16), (byte)(c >> 8), (byte)c, 255));
    }
}
