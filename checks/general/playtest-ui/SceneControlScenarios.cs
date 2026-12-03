using ProbablyOverhaul.Shop;
using System.Collections;
using ProbablyOverhaul.Presentation;
using ProbablyOverhaul.Story;
using ProbablyOverhaul.Story.Content;
using ProbablyOverhaul.Unity;
using UnityEngine;

namespace ProbablyOverhaul.InputChecks;

internal sealed partial class InputScenarios
{
    private IEnumerator EquipAtCounter()
    {
        var shop = Scene.Session;
        var flags = shop.Player.Get<StoryFlags>();
        bool unlocked = shop.Get<CounterSecuritySession>().SidearmUnlocked;
        var source = Object.FindObjectOfType<StoreUIManager>(true);
        var rack = Scene.ViewResources.SidearmControl;
        try
        {
            flags.Set(ShopStoryContent.SidearmUnlocked, true);
            Check(shop.Get<CounterSecuritySession>().CanDrawSidearm && rack.activeInHierarchy, "eligible customer and story unlock expose the rack");
            var control = rack.GetComponent<SceneControlInput>();
            var point = (Vector2)source.mainCamera.GetComponent<Camera>().WorldToScreenPoint(rack.transform.position);
            yield return pointer.HoldAt(control, point, .05f);
            Check(!shop.Get<CounterSecuritySession>().IsAiming, "releasing early leaves the sidearm in its rack");
            yield return pointer.HoldAt(control, point, .48f, leave:true);
            Check(!shop.Get<CounterSecuritySession>().IsAiming, "leaving the rack cancels the hold");
            yield return pointer.HoldAt(control, point, .48f);
            yield return new WaitForSeconds(.55f);
            Check(shop.Get<CounterSecuritySession>().IsAiming && source.shootingCamera.activeInHierarchy && source.arm.activeInHierarchy &&
                source.shootingUI.activeInHierarchy && !source.mainCamera.activeSelf, "hold and release equips with the installed close-up, arm and HUD");
            yield return Screenshot("equipped-sidearm");
            yield return pointer.Click(Object.FindObjectOfType<ShopAimInput>(), 1);
            yield return new WaitForSeconds(.55f);
            Check(!shop.Get<CounterSecuritySession>().IsAiming && source.mainCamera.activeInHierarchy && !source.arm.activeSelf &&
                !source.shootingUI.activeSelf, "secondary click holsters and restores the counter");
        }
        finally { flags.Set(ShopStoryContent.SidearmUnlocked, unlocked); }
    }
}
