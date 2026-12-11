using ProbablyOverhaul.Adapters.Vanilla;

namespace SupplyPack;

public sealed class SupplyPackEntry : IMod
{
    private ModManifest manifest;

    public void Init(ModManifest manifest) => this.manifest = manifest;

    public void OnEnable()
    {
        var content = ModHelper.Lookup<InstalledGameContent>(
            InstalledGameContent.ModId,
            InstalledGameContent.ServiceKey);

        // manifest.ID 与短来源名不同时传入 manifest 完成绑定
        content.Register(new SupplyPackContent(), manifest);
    }

    public void OnDisable() { }
}
