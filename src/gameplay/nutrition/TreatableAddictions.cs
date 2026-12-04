using System;
using System.Collections.Generic;
using ProbablyOverhaul.Components;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Shop;
using ProbablyOverhaul.Players;

namespace ProbablyOverhaul.Nutrition;

/// <summary>The source removes its own effect from the treated player on success.</summary>
public interface ITreatableAddiction
{
    bool TryTreat(Player player);
}

/// <summary>Optional nightly information from a treatment's currently mounted effect.</summary>
public interface IAddictionNightReport
{
    void WriteNightReport(ShopSession shop);
}

/// <summary>Derived from the effects attached to this player. Each source registers on attachment
/// and unregisters on detachment, including when its treatment succeeds.</summary>
public sealed class TreatableAddictions : IHostComponentLifetime
{
    private readonly Player owner;
    private sealed class Treatment
    {
        internal ITreatableAddiction Source { get; }
        internal IDisposable Effect { get; set; }
        internal Treatment(ITreatableAddiction source) => Source = source;
    }
    private readonly List<Treatment> sources = new();
    private bool removed;
    internal TreatableAddictions(Player owner) => this.owner = owner;
    private event Action<ShopSession> nightReport;
    internal static void Configure(RegistrationPlan plan) => plan.OnRegister(BuiltInFlows.PlayerProperties, writer =>
    {
        writer.Define(ShopPlayerProperties.AlcoholDependence, false, (a, b) => a || b);
        writer.Define(ShopPlayerProperties.DaysSinceAlcoholUse, 0, WithdrawalEffect.AddDays);
        writer.Define(ShopPlayerProperties.NicotineDependence, false, (a, b) => a || b);
        writer.Define(ShopPlayerProperties.DaysSinceNicotineUse, 0, WithdrawalEffect.AddDays);
        writer.Define(ShopPlayerProperties.DaysSinceNarcoticRelief, 999, WithdrawalEffect.AddDays);
        writer.Define(ShopPlayerProperties.NarcoticDependence, false, (a, b) => a || b);
        writer.Define(ShopPlayerProperties.DaysSinceNarcoticUse, 0, WithdrawalEffect.AddDays);
        writer.OnPlayerCreated(player => player.Set(new TreatableAddictions(player)));
        writer.OnShopCreated(shop => shop.NightSettling.Subscribe(night =>
        {
            if (night.Shop.Player.TryGet<TreatableAddictions>(out var addictions)) addictions.nightReport?.Invoke(night.Shop);
        }));
    });
    public int Count => sources.Count;
    public void Register(ITreatableAddiction source, Func<Player, IDisposable> mount = null)
    {
        owner.RequireAccess();
        if (removed) throw new ObjectDisposedException(nameof(TreatableAddictions));
        if (source == null) throw new ArgumentNullException(nameof(source));
        foreach (var registered in sources) if (ReferenceEquals(registered.Source, source)) return;
        var entry = new Treatment(source);
        sources.Add(entry);
        try
        {
            var effect = mount?.Invoke(owner);
            // An observer of the new modifier can remove this registration during mount.
            if (!sources.Contains(entry)) { effect?.Dispose(); return; }
            entry.Effect = effect;
            if (effect is IAddictionNightReport report) nightReport += report.WriteNightReport;
        }
        catch { sources.Remove(entry); throw; }
    }
    public void Unregister(ITreatableAddiction source)
    {
        owner.RequireAccess();
        for (int i = 0; i < sources.Count; i++)
            if (ReferenceEquals(sources[i].Source, source))
            {
                var effect = sources[i].Effect;
                sources.RemoveAt(i);
                if (effect is IAddictionNightReport report) nightReport -= report.WriteNightReport;
                effect?.Dispose();
                return;
            }
    }
    public bool TryTreat(Random random)
    {
        owner.RequireAccess();
        if (random == null) throw new ArgumentNullException(nameof(random));
        return sources.Count > 0 && sources[random.Next(sources.Count)].Source.TryTreat(owner);
    }
    public void OnRemoved()
    {
        removed = true;
        nightReport = null;
        if (sources.Count == 0) return;
        var pending = sources.ToArray();
        sources.Clear();
        List<Exception> failures = null;
        foreach (var entry in pending)
            try { entry.Effect?.Dispose(); }
            catch (Exception error) { (failures ??= new()).Add(error); }
        if (failures != null) throw new AggregateException(failures);
    }
}
