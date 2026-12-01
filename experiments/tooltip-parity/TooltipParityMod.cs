using System;
using ProbablyOverhaul.Adapters.Vanilla;

namespace ProbablyOverhaul.Integration;

/// <summary>Diagnostic-only Run Check. Ordinary PO gameplay owns menu startup and shop entry.</summary>
public sealed class TooltipParityMod : IMod
{
    private string modId;
    private TooltipParityCapture capture;
    public void Init(ModManifest manifest) => modId = manifest.ID;
    public void OnEnable()
    {
        if (Array.IndexOf(Environment.GetCommandLineArgs(), TooltipParityCapture.Argument) < 0) return;
        var installed = ModHelper.Lookup<InstalledGameContent>(InstalledGameContent.ModId, InstalledGameContent.ServiceKey);
        capture = new TooltipParityCapture(installed, modId);
        installed.Register(capture);
    }
    public void OnDisable() { capture?.Stop(); capture = null; }
}
