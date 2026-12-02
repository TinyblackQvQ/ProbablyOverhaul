using System.Collections;
using System.Linq;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Shop;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ProbablyOverhaul.InputChecks;

internal sealed partial class InputScenarios
{
    private IEnumerator ExchangeSheet()
    {
        var shop = Scene.Session;
        var ledger = shop.Get<UndergroundExchange>();
        var factory = installed.Framework.ItemFactory;
        var initial = ledger.SaveState(factory);
        var item = Item("exchange_directive");
        Check(shop.Counter.PlaceInFirstSpace(item),"place the exchange directive");
        var target = new ShopWindowTarget(ShopArea.Counter,item);
        try
        {
            var rotations = new[] {
                new[] { "security", "engineering", "market_favor" },
                new[] { "medical", "seeds", "immunivax" },
                new[] { "medical_supplies", "medical", "market_favor" }
            };
            for (int i = 0; i < rotations.Length; i++)
            {
                var state = (JObject)initial.DeepClone();
                state["featured"] = new JArray(rotations[i].Select(id => Id("exchange_offer/"+id).FullId));
                ledger.RestoreState(state,factory);
                Scene.DoubleClickItem(target,null);
                yield return null;
                var paper = Scene.WindowRoot.GetComponentsInChildren<RectTransform>().Single(r => r.name == "_ExchangePanel");
                Canvas.ForceUpdateCanvases();
                var lists = paper.GetComponentsInChildren<VerticalLayoutGroup>();
                foreach (var section in lists)
                {
                    var rows = section.transform.Cast<RectTransform>().Where(r => r.gameObject.activeSelf).ToArray();
                    bool permanent = section.name == "PermaSection";
                    Check(rows.Length == (permanent ? 7 : 3),"exchange sheet shows the visible offers in "+section.name);
                    for (int j=1; j<rows.Length; j++)
                    {
                        var above = rows[j-1]; var below = rows[j];
                        float bottom = above.anchoredPosition.y - above.rect.height * above.pivot.y;
                        float top = below.anchoredPosition.y + below.rect.height * (1-below.pivot.y);
                        Check(Mathf.Abs(bottom - top - section.spacing) < .1f,"consecutive exchange rows respect their own height and the section gap");
                    }
                    if (permanent)
                        Check(rows[2].Find("OutputGroup").GetComponentsInChildren<Image>().Length == 0,
                            "random legal rewards are described without a fixed product picture");
                }
                Check(lists.Length == 2,"permanent and promotional exchanges have independent layouts");
                if (i == 0)
                    yield return ViewCapture.Save("po-exchange",()=>new JObject {
                        ["window"] = ViewCapture.Node(paper),
                        ["images"] = new JArray(paper.GetComponentsInChildren<Image>().Select(image=>ViewCapture.Node(image.rectTransform))),
                        ["texts"] = new JArray(paper.GetComponentsInChildren<TMP_Text>().Select(text=>ViewCapture.Node(text.rectTransform)))
                    });
                Scene.DoubleClickItem(target,null);
                yield return null;
            }
        }
        finally { ledger.RestoreState(initial,factory); item.Destroy(); }
    }
}
