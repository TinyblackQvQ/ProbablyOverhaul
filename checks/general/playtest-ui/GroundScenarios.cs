using System;
using System.Collections;
using System.Linq;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Shop;
using ProbablyOverhaul.Unity;
using UnityEngine;
using UnityEngine.UI;

namespace ProbablyOverhaul.InputChecks;

internal sealed partial class InputScenarios
{
    private IEnumerator WednesdayTransitCard()
    {
        var shop = Scene.Session;
        fixture.SetDay(3);
        var window = Scene.Windows.Open(ShopWindows.Transit);
        string previous = shop.Texts.Locale;
        try
        {
            shop.Texts.SetLocale("en");
            yield return null;
            var card = Scene.WindowRoot.GetComponentsInChildren<Button>().Single(button => button.name == "dumping_ground");
            var lines = card.transform.Find("Events").GetComponentsInChildren<TMPro.TMP_Text>().Select(label => label.text).ToArray();
            Check(lines.Contains("Fresh Dump") && lines.Contains("Junk 50% less likely") && lines.Contains("Injuries 25% more likely"),
                "Wednesday transit card renders its two formatted English modifiers");
            if (previous != "en")
            {
                shop.Texts.SetLocale(previous);
                yield return null;
                var translated = Scene.WindowRoot.GetComponentsInChildren<Button>().Single(button => button.name == "dumping_ground");
                var labels = translated.transform.Find("Events").GetComponentsInChildren<TMPro.TMP_Text>();
                Check(labels.All(label => !label.text.Contains("::") && !label.text.Contains("{0}")) &&
                    labels.Any(label => label.text.Contains("50")) && labels.Any(label => label.text.Contains("25")),
                    "open transit card redraws modifiers when the language changes");
            }
        }
        finally { Scene.Windows.Close(window); shop.Texts.SetLocale(previous); }
    }

    private IEnumerator GroundPointerChecks()
    {
        var shop = Scene.Session;
        var ground = shop.Get<ShopTravel>().OutingGround;
        var item = Item("crypto_module_sec");
        Check(ground.Place(item, 0, 0), "place a two-cell item for the ground pointer check");
        yield return null; yield return null;

        bool previous = shop.FollowStorageLayout;
        try
        {
            foreach (bool follow in new[] { false, true })
            {
                shop.FollowStorageLayout = follow;
                var input = Scene.TravelLayer.GetComponentsInChildren<OutingGridInput>().Single(grid => grid.Pocket == OutingPocket.Ground);
                Vector2 At(float x, float y)
                {
                    var r = input.Rect.rect;
                    return pointer.Screen(input.Rect, new Vector2(r.xMin + x * r.width / input.Width, r.yMax - y * r.height / input.Height));
                }
                int start = follow ? 2 : 0;
                int finish = follow ? 0 : 2;
                var from = At(start + 1f, .5f);
                yield return pointer.Move(from);
                yield return null;
                var rim = input.Rect.Find("Hovered sprite outline")?.GetComponent<Image>();
                Check(rim && rim.isActiveAndEnabled && !rim.raycastTarget && rim.sprite == Scene.ViewResources.SpriteFor(item),
                    "hovering the ground item draws its silhouette");
                yield return pointer.Move(At(follow ? .25f : 3.75f, .5f));
                yield return null;
                Check(!rim.isActiveAndEnabled, "moving to empty ground removes its silhouette");

                var centers = follow ? new[] { 1.9f, 1.6f, 1.4f, 1.1f } : new[] { 1.4f, 1.6f, 1.95f, 2.05f, 2.65f };
                var origins = follow ? new[] { 1, 1, 0, 0 } : new[] { 0, 1, 1, 1, 2 };
                var points = centers.Select(x => At(x, .5f)).ToArray();
                var inventory = Scene.TravelLayer.Find("Dragged outing items");
                yield return pointer.TraceDrag(input, from, points, i =>
                {
                    var ghost = inventory.Find(item.DisplayName) as RectTransform;
                    if (!ghost || Vector2.Distance(pointer.Screen(ghost, ghost.rect.center), points[i]) > 1f)
                        throw new InvalidOperationException($"Ground drag sample {i} jumped away from the cursor (follow={follow}).");
                    var cells = input.Rect.Find("Placement").GetComponentsInChildren<Image>()
                        .Where(cell => cell.isActiveAndEnabled).OrderBy(cell => cell.rectTransform.anchoredPosition.x).ToArray();
                    if (cells.Length != 2 || !Mathf.Approximately(cells[0].rectTransform.anchoredPosition.x, origins[i] * Scene.ViewResources.CellSize) ||
                        cells.Any(cell => cell.sprite != Scene.ViewResources.Highlight))
                        throw new InvalidOperationException($"Ground drop preview disagrees with the expected footprint at sample {i} (follow={follow}).");
                });
                Check(ground.GetItem(finish, 0) == item && ground.GetItem(finish + 1, 0) == item,
                    $"continuous ghost, preview and final placement agree across cell edges (follow={follow})");
                yield return null;
            }
        }
        finally { shop.FollowStorageLayout = previous; }
    }

    private IEnumerator GroundContainerChecks(IGameItem first, IGameItem second)
    {
        var shop=Scene.Session;
        var bag=Item("fanny_pack");
        Check(shop.Get<ShopTravel>().DropOnOutingGround(bag) && shop.Get<ShopTravel>().TryMoveOutingItem(bag,OutingPocket.LeftHand),"collect a newly found bag");
        yield return null; yield return null;
        OutingGridInput Pocket(OutingPocket id)=>Scene.TravelLayer.GetComponentsInChildren<OutingGridInput>().Single(input=>input.Pocket==id);
        var hand=Pocket(OutingPocket.LeftHand);
        yield return pointer.Click(hand); yield return pointer.Click(hand);
        yield return null;
        var slot=Scene.WindowRoot.GetComponentsInChildren<ShopInnerSlot>().First(s=>s.Target.Item==bag && s.Index==4);
        var root=slot.GetComponentsInParent<RectTransform>().First(r=>r.name=="Shop window");
        root.anchoredPosition=new Vector2(24,-24);
        Vector2 OnGround(OutingGridInput ground,IGameItem item)
        {
            var cell=shop.Get<ShopTravel>().OutingGround.Position(item).MainIndex;
            var r=ground.Rect.rect;
            return pointer.Screen(ground.Rect,new Vector2(r.xMin+(cell%ground.Width+.5f)*r.width/ground.Width,
                r.yMax-(cell/ground.Width+.5f)*r.height/ground.Height));
        }
        var ground=Pocket(OutingPocket.Ground);
        var destination=(RectTransform)slot.transform;
        var at=pointer.Screen(destination,destination.rect.center);
        pointer.RequireHit(slot,at);
        yield return pointer.Drag(ground,OnGround(ground,first),at);
        yield return null;
        Check(slot.Item==first && bag.Storage.GetSlot(4).Item==first && !shop.Get<ShopTravel>().OutingGround.Contains(first),
            "drag from scavenging ground into the newly opened bag updates its selected cell");
        ground=Pocket(OutingPocket.Ground); hand=Pocket(OutingPocket.LeftHand);
        yield return pointer.Drag(ground,OnGround(ground,second),pointer.Screen(hand.Rect,hand.Rect.rect.center));
        yield return null;
        Check(((IItemGridStorage)bag.Storage).TryGetPlacement(second,out _) && !shop.Get<ShopTravel>().OutingGround.Contains(second),
            "the occupied hand socket accepts a drop into its bag without replacing the bag");
        Scene.DoubleClickItem(new ShopWindowTarget(OutingPocket.LeftHand,bag),null);
    }
}
