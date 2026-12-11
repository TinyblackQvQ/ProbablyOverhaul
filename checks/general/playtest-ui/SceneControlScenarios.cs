using ProbablyOverhaul.Dialogue;
using ProbablyOverhaul.Shop;
using System.Collections;
using System.Linq;
using ProbablyOverhaul.Chemistry;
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
            Check(!source.arm.transform.Find("_MuzzleFlash").gameObject.activeInHierarchy && !source.worldInteractCanvas.activeInHierarchy &&
                !source.paperUICanvasObject.activeInHierarchy && !source.storeCreditDisplay.creditDisplayText.gameObject.activeInHierarchy &&
                Scene.ViewResources.Dialogue.clientBubble.gameObject.activeInHierarchy,"aim starts with a resting arm, hidden shop labels and a customer reaction");
            var pose = source.arm.transform.localPosition;
            yield return pointer.Click(Scene.ViewResources.Dialogue.clientBubble.gameObject.transform);
            Check(shop.Get<CounterSecuritySession>().IsAiming && shop.CurrentVisit?.Data["arrest.shot"] == null,
                "the visible reaction bubble consumes the primary click before the armed backdrop");
            yield return new WaitForSeconds(.12f);
            Check(pose != source.arm.transform.localPosition,"the resting hand moves before the first shot");
            yield return Screenshot("equipped-sidearm");
            yield return new WaitForSeconds(1);
            Check(!Scene.ViewRoot.gameObject.activeInHierarchy,"the normal inventory is hidden during the input check");
            yield return pointer.ClickAt(new Vector2(Screen.width*.25f,Screen.height*.7f), 1);
            yield return new WaitForSeconds(.55f);
            Check(!shop.Get<CounterSecuritySession>().IsAiming && source.mainCamera.activeInHierarchy && !source.arm.activeSelf &&
                !source.shootingUI.activeSelf && shop.CurrentVisit == null, "secondary click holsters and dismisses the ordinary visitor");
        }
        finally { flags.Set(ShopStoryContent.SidearmUnlocked, unlocked); }
    }

    private IEnumerator CounterEffects()
    {
        var shop = Scene.Session;
        var drain = Scene.ViewRoot.GetComponentsInChildren<ShopFixtureDrop>().Single(f => f.Facility.Equals(ShopWaterSupply.DrainFixture));
        var rect = (RectTransform)drain.transform;
        yield return pointer.Move(pointer.Screen(rect,rect.rect.center));
        var outline = Scene.ViewRoot.GetComponentsInChildren<UnityEngine.UI.Image>().Single(i => i.name == "Hovered sprite outline");
        Check(outline.sprite == drain.GetComponent<UnityEngine.UI.Image>().sprite && !outline.raycastTarget,"drain hover outlines its installed sprite");
        shop.Get<ShopStorefront>().SetShutterOpen(true);
        var visitor = new ShopVisit(Id("customer/pharmacist"));
        shop.Get<ShopVisitQueue>().Enqueue(visitor,next:true);
        Check(shop.Get<ShopVisitQueue>().TryCallNext() && shop.CurrentVisit == visitor,"admit test visitor");
        float arriveBy = Time.time + 6f;
        while (!Scene.ViewResources.Actor.AtCounter && Time.time < arriveBy) yield return null;
        Check(Scene.ViewResources.Actor.AtCounter, "visitor reached the normal dialogue position");
        yield return new WaitForEndOfFrame();
        var native = Object.FindObjectOfType<StoreUIManager>(true);
        var normalCamera = native.mainCamera.GetComponent<Camera>();
        var bubble = (RectTransform)Scene.ViewResources.Dialogue.clientBubble.gameObject.transform;
        var namePlate = (RectTransform)Scene.ViewResources.Dialogue.clientNameBubble.transform;
        var normalPosition = pointer.Screen(bubble, Vector2.zero);
        var worldAnchor = normalCamera.ScreenToWorldPoint(new Vector3(normalPosition.x, normalPosition.y, -normalCamera.transform.position.z));
        float PixelsPerUnit() => Vector2.Distance(pointer.Screen(bubble, Vector2.right), pointer.Screen(bubble, Vector2.zero));
        var textScale = PixelsPerUnit();
        var nameOffset = pointer.Screen(namePlate, Vector2.zero) - normalPosition;
        var glassPosition = native.StoreGlass.gameObject.transform.position;
        var magnifier = Scene.ViewResources.CustomerViewportControl;
        var controlPoint = native.mainCamera.GetComponent<Camera>().WorldToScreenPoint(magnifier.GetComponent<Collider2D>().bounds.center);
        yield return pointer.HoldAt(magnifier.GetComponent<SceneControlInput>(),controlPoint,0);
        yield return new WaitForSeconds(.8f);
        var camera = native.shootingCamera.GetComponent<Camera>();
        var point = new Vector2(Screen.width*.75f,Screen.height*.65f);
        var originalSize = LetterboxManager.GetIntendedOrthographicSize(camera);
        Check(native.zoomUI.activeInHierarchy && native.magnifyingScreen.activeInHierarchy && !native.arm.activeSelf &&
            !Scene.ViewRoot.gameObject.activeInHierarchy,"the customer viewport owns the close-up");
        void CheckProjection()
        {
            var at = pointer.Screen(bubble, Vector2.zero);
            Check(Vector2.Distance(at, camera.WorldToScreenPoint(worldAnchor)) < 1 &&
                Vector2.Distance(pointer.Screen(namePlate, Vector2.zero) - at, nameOffset) < 1 && Mathf.Abs(PixelsPerUnit() - textScale) < .01f,
                "the speaker follows the viewport camera with the same font scale and nameplate spacing");
        }
        CheckProjection();
        yield return pointer.ClickAt(point);
        yield return new WaitForEndOfFrame();
        Check(Mathf.Approximately(LetterboxManager.GetIntendedOrthographicSize(camera),originalSize/native.magnifyZoomFactor),"viewport click zooms");
        CheckProjection();
        yield return pointer.ClickAt(point);
        Check(Mathf.Approximately(LetterboxManager.GetIntendedOrthographicSize(camera),originalSize),"second click restores magnification");
        yield return pointer.ClickAt(point,1);
        yield return new WaitForSeconds(.6f);
        Check(native.mainCamera.activeInHierarchy && native.magnifyingScreenCollapsed.activeInHierarchy && Scene.ViewRoot.gameObject.activeInHierarchy,
            "leaving the viewport restores the counter and its control");
        Check(Vector2.Distance(pointer.Screen(bubble,Vector2.zero),normalPosition) < 1,"return restores the normal speaker position");
        visitor = new ShopVisit(Id("customer/pharmacist"));
        shop.Get<ShopVisitQueue>().Enqueue(visitor,next:true);
        float counterX = Scene.ViewResources.Actor.transform.position.x;
        yield return EquipAtCounter();
        bool leftRight = false;
        arriveBy = Time.time + 12f;
        while (shop.CurrentVisit == null && Time.time < arriveBy)
        {
            leftRight |= Scene.ViewResources.Actor.enabled && Scene.ViewResources.Actor.transform.position.x > counterX + .1f;
            yield return null;
        }
        Check(leftRight && shop.CurrentVisit == visitor, "the dismissed customer exits right before the queued visitor is called");
        while (!Scene.ViewResources.Actor.AtCounter && Time.time < arriveBy) yield return null;
        Check(Scene.ViewResources.Actor.AtCounter, "the second visitor has reached the counter");
        shop.Player.Get<StoryFlags>().Set(ShopStoryContent.SidearmUnlocked,true);
        var security = shop.Get<CounterSecuritySession>();
        Check(security.TryAct(shop.Player,visitor,CounterAction.Draw),"draw again for the impact check");
        yield return new WaitForSeconds(2);
        yield return pointer.ClickAt(point);
        bool wound = false, fall = false;
        float deadline = Time.time + 4f;
        while (Time.time < deadline && !native.mainCamera.activeSelf)
        {
            wound |= native.shootingWoundRenderer.gameObject.activeInHierarchy && native.shootingWoundRenderer.sprite;
            fall |= native.shootingBodyRenderer.gameObject.activeInHierarchy && !Scene.ViewResources.Actor.enabled;
            yield return null;
        }
        Check(wound && fall && native.mainCamera.activeInHierarchy && native.body.activeInHierarchy &&
            !Scene.ViewResources.Actor.enabled && !native.shootingBodyRenderer.gameObject.activeInHierarchy,
            "impact and fall precede the officers' view, with the standing visitor replaced by the body");
        yield return Screenshot("counter-after-impact");
        deadline = Time.time + 6f;
        while (Time.time < deadline && !Scene.ViewResources.Dialogue.secBubble.gameObject.activeInHierarchy) yield return null;
        Check(Scene.ViewResources.Dialogue.secBubble.gameObject.activeInHierarchy && !Scene.ViewResources.Actor.enabled &&
            Scene.ViewResources.ArrestArtwork.Lead.enabled && !Scene.ViewResources.ArrestArtwork.Partner.enabled &&
            native.StoreGlass.gameObject.transform.position == glassPosition &&
            shop.Get<DialogueSession>().Current?.Position == ProbablyOverhaul.Dialogue.DialogueSpeakerPosition.Security,
            "only the shooting investigator arrives and speaks, with the counter glass open");
    }
}
