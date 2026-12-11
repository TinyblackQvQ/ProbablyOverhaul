using ProbablyOverhaul.Content;
using ProbablyOverhaul.Manufacturing;
using ProbablyOverhaul.Resources;

namespace ManufacturingGuide;

public static class RegisterGunLayout
{
    public static void Register(RegistrationPlan plan)
    {
        var gunId = new ResourceId("mfgguide", "item", "carbine");
        var opticId = new ResourceId("ps", "item", "rds");
        var spriteId = new ResourceId("mfgguide", "sprite", "mods/carbine_rds");

        plan.OnRegister(EquipmentSockets.Layouts, layouts =>
            layouts.DefineVanilla(gunId, layout => layout.SetAnchor(EquipmentSocketKind.Rail, 12f, 8f)));

        plan.OnRegister(EquipmentArtwork.Placements, artwork =>
            artwork.SetPlacement(opticId, gunId, spriteId, offsetX: 12f, offsetY: 8f));
    }
}
