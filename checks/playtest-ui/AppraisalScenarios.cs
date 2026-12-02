using System.Collections;
using System.Linq;
using ProbablyOverhaul.Shop;
using ProbablyOverhaul.Story;
using ProbablyOverhaul.Unity;
using UnityEngine;
using UnityEngine.UI;

namespace ProbablyOverhaul.InputChecks;

internal sealed partial class InputScenarios
{
    private IEnumerator AppraisalTypes()
    {
        var shop = Scene.Session;
        var flags = shop.Player.Get<StoryFlags>();
        int previous = flags.Get<int>("appraisal.rank");
        var cert = Item("cert1");
        Check(shop.Counter.PlaceInFirstSpace(cert),"place an owned appraisal certificate");
        var target = new ShopWindowTarget(ShopArea.Counter,cert);
        foreach (int rank in new[] {0,3})
        {
            flags.Set("appraisal.rank",rank);
            Scene.DoubleClickItem(target,null);
            Check(Scene.Windows.TryGetOpen(ShopWindows.AppraisalTypes,out var window),"certificate opens the registered appraisal form");
            var root = ((AppraisalCertificateWindow)window).Surface;
            var scroll = root.GetComponentInChildren<ScrollRect>();
            var toggles = scroll.content.GetComponentsInChildren<Toggle>();
            var types = AppraisalGuild.Unlocked(shop);
            Check(toggles.Length == types.Length && toggles.Length == AppraisalItemRegistry.GetUnlocked(rank).Count,
                "all currently unlocked appraisal types have one visible toggle");
            yield return ViewCapture.Save("po-appraisal-"+rank,()=>ViewCapture.Form(root));
            if (rank == 0)
            {
                Check(!toggles[0].interactable && toggles[0].isOn,"the entry-rank certificate cannot exclude its only appraisal type");
            }
            else
            {
                for (int i=0; i<toggles.Length-1; i++) yield return pointer.Click(toggles[i]);
                Check(toggles.Last().isOn && !toggles.Last().interactable && AppraisalGuild.Pool(shop).Length == 1,
                    "blocking types leaves the last allowed toggle on and disabled");
                for (int i=0; i<toggles.Length-1; i++) yield return pointer.Click(toggles[i]);
                Check(toggles.All(t => t.interactable && t.isOn),"clearing exclusions restores every master-rank toggle");
            }
            var dismiss = root.GetComponentsInChildren<Button>().Single(b => b.transform.IsChildOf(root.Find("Content/Actions")));
            yield return pointer.Click(dismiss);
            Check(!Scene.Windows.IsOpen(ShopWindows.AppraisalTypes),"the form's close button dismisses the paper window");
        }
        flags.Set("appraisal.rank",previous);
        cert.Destroy();
    }
}
