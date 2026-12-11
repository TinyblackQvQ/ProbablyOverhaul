using ProbablyOverhaul.Adapters.Vanilla;

namespace SupplyPack;

#region mod-entry
public sealed class SupplyPackEntry : IMod
{
    private ModManifest manifest;

    public void Init(ModManifest manifest)
    {
        this.manifest = manifest;
    }

    public void OnEnable()
    {
        var content = ModHelper.Lookup<InstalledGameContent>(
            InstalledGameContent.ModId,
            InstalledGameContent.ServiceKey);

        // manifest.ID ("example.supplypack") 与短来源名 ("supplypack") 不同，传入 manifest 完成绑定
        content.Register(new SupplyPackContent(), manifest);
    }

    public void OnDisable() { }
}
#endregion
