using System;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Salvage;
using UnityEngine;

namespace ProbablyOverhaul.Adapters.Vanilla;

/// <summary>Loads stock handcrafted Ruined Machine section JSON files bundled under Unity Resources/RuinedMachineLayouts.</summary>
public static class VanillaRuinedMachineLayouts
{
    public static void Configure(RegistrationPlan plan, Action<Exception> reportError = null)
    {
        if (plan == null) throw new ArgumentNullException(nameof(plan));
        plan.OnRegister(BuiltInFlows.RuinedMachineLayouts, writer =>
        {
            var assets = UnityEngine.Resources.LoadAll<TextAsset>(RuinedMachineLayoutLoader.ResourceFolder);
            if (assets == null) return;
            var seen = new System.Collections.Generic.HashSet<ResourceId>();
            for (int i = 0; i < assets.Length; i++)
            {
                var asset = assets[i];
                if (asset == null || string.IsNullOrWhiteSpace(asset.text)) continue;
                try
                {
                    var tempKey = new ResourceId(ResourceId.VanillaSource, "ruined_machine_layout", asset.name);
                    var parsed = RuinedMachineLayoutLoader.ParseJson(tempKey, asset.text, asset.name);
                    string section = parsed.IsInternal ? "internal" : "external";
                    var compositeKey = new ResourceId(ResourceId.VanillaSource, "ruined_machine_layout",
                        $"{parsed.Size}_{section}_{parsed.LayoutId}");
                    var layout = new RuinedMachineLayoutDefinition(compositeKey, parsed.LayoutId, parsed.Size,
                        parsed.Section, parsed.Weight, parsed.Enabled, parsed.Intro, parsed.Note, parsed.Items);
                    if (seen.Add(layout.Id))
                        writer.Register(layout);
                }
                catch (Exception ex)
                {
                    reportError?.Invoke(ex);
                }
            }
        });
    }
}
