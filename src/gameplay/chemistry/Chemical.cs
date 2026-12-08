using System;
using System.Collections.Generic;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.Chemistry;

/// <summary>Shared matter properties. Reaction and thermal calculations belong to external services.</summary>
public sealed class Chemical
{
    public const double DefaultBoilingHeatRatio = 540.0;
    public const double DefaultFreezingHeatRatio = 80.0;
    private double? boilingPoint, freezingPoint, decompositionTemperature;
    private double? latentHeatOfVaporization, latentHeatOfFusion;
    private Chemical boilingProduct, freezingProduct;
    private bool disappearOnBoiling = true, disappearOnFreezing;
    private double density = 1, specificHeatCapacity = 1;
    private int? particleSize;
    public ResourceId Id { get; }
    /// <summary>Optional default particle size when no water-treatment rule overrides this chemical.</summary>
    public int? ParticleSize
    {
        get => particleSize;
        set
        {
            RequireThermalSetup();
            if (value < 0) throw new ArgumentOutOfRangeException(nameof(value));
            particleSize = value;
        }
    }
    public double Euphoria { get; private set; }
    public double Toxicity { get; private set; }
    public void SetScannerEffects(double euphoria, double toxicity)
    {
        RequireThermalSetup();
        ChemicalCatalog.ValidateProperty(euphoria); ChemicalCatalog.ValidateProperty(toxicity);
        if (euphoria < 0 || toxicity < 0) throw new ArgumentOutOfRangeException();
        Euphoria = euphoria; Toxicity = toxicity;
    }
    public int ColorRgb { get; private set; } = 0x67aaa5;
    public int ColorWeight { get; private set; } = 1;
    public void SetLiquidColor(int rgb, int weight = 1)
    {
        if (Catalog.IsReady) throw new InvalidOperationException("Configure liquid appearance before publication.");
        if ((uint)rgb > 0xffffff || weight <= 0) throw new ArgumentOutOfRangeException();
        ColorRgb = rgb; ColorWeight = weight;
    }
    /// <summary>Ordinary definition configuration, edited during content setup.</summary>
    public double? BoilingPoint
    {
        get => boilingPoint;
        set
        {
            ChemicalCatalog.ValidateProperty(value);
            bool changed = value != boilingPoint;
            boilingPoint = value;
            if (changed && Catalog.IsReady) Catalog.RefreshVolatileChemicals();
        }
    }
    public double? FreezingPoint
    {
        get => freezingPoint;
        set
        {
            ChemicalCatalog.ValidateProperty(value);
            bool changed = value != freezingPoint;
            freezingPoint = value;
            if (changed && Catalog.IsReady) Catalog.RefreshVolatileChemicals();
        }
    }
    public double? DecompositionTemperature { get => decompositionTemperature; set { ChemicalCatalog.ValidateProperty(value); decompositionTemperature = value; } }
    /// <summary>Optional latent heat of vaporization in J/g. Unset derives from SpecificHeatCapacity using DefaultBoilingHeatRatio.</summary>
    public double? LatentHeatOfVaporization
    {
        get => latentHeatOfVaporization;
        set { RequireThermalSetup(); ValidateLatentHeat(value, density); latentHeatOfVaporization = value; }
    }
    /// <summary>Optional latent heat of fusion in J/g. Unset derives from SpecificHeatCapacity using DefaultFreezingHeatRatio.</summary>
    public double? LatentHeatOfFusion
    {
        get => latentHeatOfFusion;
        set { RequireThermalSetup(); ValidateLatentHeat(value, density); latentHeatOfFusion = value; }
    }
    /// <summary>Optional conversion target when boiling. Null removes the vaporized substance if DisappearOnBoiling is true.</summary>
    public Chemical BoilingProduct
    {
        get => boilingProduct;
        set
        {
            RequireThermalSetup();
            if (value != null)
            {
                if (!ReferenceEquals(value.Catalog, Catalog))
                    throw new ArgumentException("Product chemical must belong to the same catalog.", nameof(value));
                ValidateNoCycle(value, static c => c.boilingProduct, nameof(value));
            }
            boilingProduct = value;
        }
    }
    /// <summary>Optional conversion target when freezing. Null keeps the frozen substance unless DisappearOnFreezing is true.</summary>
    public Chemical FreezingProduct
    {
        get => freezingProduct;
        set
        {
            RequireThermalSetup();
            if (value != null)
            {
                if (!ReferenceEquals(value.Catalog, Catalog))
                    throw new ArgumentException("Product chemical must belong to the same catalog.", nameof(value));
                ValidateNoCycle(value, static c => c.freezingProduct, nameof(value));
            }
            freezingProduct = value;
        }
    }
    public bool DisappearOnBoiling { get => disappearOnBoiling; set { RequireThermalSetup(); disappearOnBoiling = value; } }
    public bool DisappearOnFreezing { get => disappearOnFreezing; set { RequireThermalSetup(); disappearOnFreezing = value; } }
    /// <summary>g/mL. Configure in chemical registration/Post, before publication and sample creation.</summary>
    public double Density { get => density; set { RequireThermalSetup(); SetThermalProperties(value, specificHeatCapacity); } }
    /// <summary>J/(g K). Configure in chemical registration/Post, before publication and sample creation.</summary>
    public double SpecificHeatCapacity { get => specificHeatCapacity; set { RequireThermalSetup(); SetThermalProperties(density, value); } }
    internal double VolumetricHeatCapacity { get; private set; } = 1; // mJ/(µL K)
    internal double EffectiveVolumetricVaporizationHeat => (latentHeatOfVaporization ?? DefaultBoilingHeatRatio * specificHeatCapacity) * density;
    internal double EffectiveVolumetricFusionHeat => (latentHeatOfFusion ?? DefaultFreezingHeatRatio * specificHeatCapacity) * density;
    internal ChemicalCatalog Catalog { get; }
    internal int Index { get; }
    internal Chemical(ChemicalCatalog catalog, int index, ResourceId id,
        double? boilingPoint, double? freezingPoint, double? decompositionTemperature, double density, double specificHeatCapacity)
    {
        Catalog = catalog; Index = index; Id = id;
        SetProperties(boilingPoint, freezingPoint, decompositionTemperature);
        SetThermalProperties(density, specificHeatCapacity);
    }
    internal void SetProperties(double? boilingPoint, double? freezingPoint, double? decompositionTemperature)
    { this.boilingPoint = boilingPoint; this.freezingPoint = freezingPoint; this.decompositionTemperature = decompositionTemperature; }
    internal void SetThermalProperties(double density, double specificHeatCapacity)
    {
        ValidateThermalProperties(density, specificHeatCapacity);
        ValidateLatentHeat(latentHeatOfVaporization, density);
        ValidateLatentHeat(latentHeatOfFusion, density);
        if (double.IsInfinity((latentHeatOfVaporization ?? DefaultBoilingHeatRatio * specificHeatCapacity) * density) ||
            double.IsInfinity((latentHeatOfFusion ?? DefaultFreezingHeatRatio * specificHeatCapacity) * density))
            throw new ArgumentOutOfRangeException(nameof(density), "Derived volumetric latent heat must be finite.");
        this.density = density; this.specificHeatCapacity = specificHeatCapacity;
        VolumetricHeatCapacity = density * specificHeatCapacity;
    }
    internal static void ValidateThermalProperties(double density, double specificHeatCapacity)
    {
        double product = density * specificHeatCapacity;
        if (!(density > 0) || !(specificHeatCapacity > 0) || !(product > 0) || double.IsInfinity(product))
            throw new ArgumentOutOfRangeException(nameof(density), "Density and specific heat must be positive and finite.");
        if (double.IsInfinity(DefaultBoilingHeatRatio * product) || double.IsInfinity(DefaultFreezingHeatRatio * product))
            throw new ArgumentOutOfRangeException(nameof(density), "Derived volumetric latent heat must be finite.");
    }
    private static void ValidateLatentHeat(double? value, double currentDensity)
    {
        if (!value.HasValue) return;
        double v = value.Value;
        if (double.IsNaN(v) || double.IsInfinity(v) || v < 0 || double.IsInfinity(v * currentDensity))
            throw new ArgumentOutOfRangeException(nameof(value), "Latent heat and volumetric latent heat must be non-negative and finite.");
    }
    private void ValidateNoCycle(Chemical candidate, Func<Chemical, Chemical> next, string paramName)
    {
        if (ReferenceEquals(candidate, this))
            throw new ArgumentException("A chemical cannot convert into itself.", paramName);
        for (var cur = candidate; cur != null; cur = next(cur))
            if (ReferenceEquals(cur, this))
                throw new ArgumentException("Phase product chain cannot contain a cycle.", paramName);
    }
    private void RequireThermalSetup()
    { if (Catalog.IsReady) throw new InvalidOperationException("Thermal properties are configured before chemical publication."); }
}

/// <summary>Resolve names during registration/loading, then bind integer-indexed references for simulation.</summary>
public sealed class ChemicalCatalog
{
    private readonly List<Chemical> chemicals = new List<Chemical>();
    private string[] lookupNames;
    private Chemical[] lookupValues;
    private readonly bool contentManaged;
    internal Chemical[] VolatileChemicals { get; private set; } = Array.Empty<Chemical>();
    internal Chemical[] FreezingChemicals { get; private set; } = Array.Empty<Chemical>();
    internal void RefreshVolatileChemicals()
    {
        var boiling = chemicals.FindAll(c => c.BoilingPoint.HasValue);
        boiling.Sort(static (a, b) =>
        {
            int cmp = a.BoilingPoint.Value.CompareTo(b.BoilingPoint.Value);
            return cmp != 0 ? cmp : a.Index.CompareTo(b.Index);
        });
        VolatileChemicals = boiling.ToArray();

        var freezing = chemicals.FindAll(c => c.FreezingPoint.HasValue);
        freezing.Sort(static (a, b) =>
        {
            int cmp = b.FreezingPoint.Value.CompareTo(a.FreezingPoint.Value);
            return cmp != 0 ? cmp : a.Index.CompareTo(b.Index);
        });
        FreezingChemicals = freezing.ToArray();
    }
    public int Count => chemicals.Count;
    public bool IsReady { get; private set; }
    public Chemical GetAt(int index) => chemicals[index];
    public bool Contains(Chemical chemical) => chemical != null && ReferenceEquals(chemical.Catalog, this);
    public ChemicalCatalog() { }
    internal ChemicalCatalog(bool contentManaged) { this.contentManaged = contentManaged; }

    public Chemical Register(ResourceId id, double? boilingPoint = null, double? freezingPoint = null,
        double? decompositionTemperature = null, double density = 1, double specificHeatCapacity = 1)
    {
        RequireStandaloneRegistration();
        return RegisterDefinition(id, boilingPoint, freezingPoint, decompositionTemperature, density, specificHeatCapacity);
    }
    internal Chemical RegisterDefinition(ResourceId id, double? boilingPoint, double? freezingPoint, double? decompositionTemperature,
        double density, double specificHeatCapacity)
    {
        if (IsReady) throw new InvalidOperationException("Chemical registration has ended.");
        if (id.Kind != "chemical" || string.IsNullOrEmpty(id.Id)) throw new ArgumentException("A chemical resource ID is required.", nameof(id));
        ValidateProperty(boilingPoint); ValidateProperty(freezingPoint); ValidateProperty(decompositionTemperature);
        Chemical.ValidateThermalProperties(density, specificHeatCapacity);
        int index = Find(id.FullId);
        if (index >= 0)
        {
            chemicals[index].SetProperties(boilingPoint, freezingPoint, decompositionTemperature);
            chemicals[index].SetThermalProperties(density, specificHeatCapacity);
            return chemicals[index];
        }
        var chemical = new Chemical(this, chemicals.Count, id, boilingPoint, freezingPoint, decompositionTemperature, density, specificHeatCapacity);
        chemicals.Add(chemical);
        return chemical;
    }
    public void CompleteRegistration() { RequireStandaloneRegistration(); PublishDefinitions(); }
    internal void PublishDefinitions()
    {
        if (IsReady) return;
        lookupNames = new string[chemicals.Count]; lookupValues = chemicals.ToArray();
        for (int i = 0; i < lookupNames.Length; i++) lookupNames[i] = lookupValues[i].Id.FullId;
        Array.Sort(lookupNames, lookupValues, StringComparer.Ordinal);
        RefreshVolatileChemicals();
        IsReady = true;
    }
    private void RequireStandaloneRegistration()
    {
        if (contentManaged) throw new InvalidOperationException("This catalog is registered and published through ContentContext/ContentRegistration.");
    }
    public bool TryGet(ResourceId id, out Chemical chemical)
    {
        int index = IsReady ? Array.BinarySearch(lookupNames, id.FullId, StringComparer.Ordinal) : Find(id.FullId);
        chemical = index < 0 ? null : IsReady ? lookupValues[index] : chemicals[index];
        return index >= 0;
    }
    public Chemical Get(ResourceId id) => TryGet(id, out var chemical) ? chemical :
        throw new KeyNotFoundException("Chemical not registered: " + id);
    private int Find(string fullId)
    {
        for (int i = 0; i < chemicals.Count; i++)
            if (StringComparer.Ordinal.Equals(chemicals[i].Id.FullId, fullId)) return i;
        return -1;
    }
    internal int GetIndex(Chemical chemical)
    {
        if (!Contains(chemical))
            throw new ArgumentException("Chemical belongs to another catalog.", nameof(chemical));
        return chemical.Index;
    }
    internal static void ValidateProperty(double? value)
    {
        if (value.HasValue && (double.IsNaN(value.Value) || double.IsInfinity(value.Value)))
            throw new ArgumentOutOfRangeException(nameof(value));
    }
}
