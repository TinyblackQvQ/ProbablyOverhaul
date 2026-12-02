using ProbablyOverhaul.Chemistry;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Presentation;
using TMPro;
using UnityEngine.UI;

namespace ProbablyOverhaul.Unity;

internal sealed class ChemicalScannerWindow : ItemToolSheet, Runtime.IUpdatable
{
    private readonly ChemicalScanner scanner;
    private int version;
    private long language;
    private bool correct,challenge;
    internal ChemicalScannerWindow(ChemicalScanner scanner,IGameItem target) : base(target) => this.scanner = scanner;
    protected override ShopPanelArtwork Artwork(ShopViewResources resources) => resources.ChemicalScanner;
    protected override Resources.ResourceId CloseSound => ShopSounds.PanelClose;
    protected override void Draw()
    {
        scene.Audio.Channel<Audio.EffectsChannel>().Play(ShopSounds.PanelBack);
        WindowUI.Button(Slot("match").GetComponent<Image>(),() =>
        {
            if (scanner.Correct(target,scene.Session)) scene.Audio.Channel<Audio.EffectsChannel>().Play(WaterScannerWindow.PrintSound);
            Refresh();
        });
        WindowUI.Button(Slot("confront").GetComponent<Image>(),() =>
        {
            if (scanner.Challenge(target,scene.Session)) scene.Audio.Channel<Audio.EffectsChannel>().Play(InspectionWindow.Exposed);
            Refresh();
        });
        Refresh();
    }
    public void OnUpdate(double elapsed)
    {
        if (version != target.Components.InformationVersion || language != scanner.Text["tested"].Revision ||
            correct != scanner.CanCorrect(target,scene.Session) || challenge != scanner.CanChallenge(target,scene.Session)) Refresh();
    }
    private void Refresh()
    {
        void Label(string id,string text) => Slot(id).GetComponent<TMP_Text>().text = text;
        Label("name",target.DisplayName);
        scanner.Describe(target,Label,(id,text) =>
        {
            Slot(id).gameObject.SetActive(text != null);
            if (text != null) Label(id+"_text",text);
        });
        correct = scanner.CanCorrect(target,scene.Session); challenge = scanner.CanChallenge(target,scene.Session);
        Slot("match").gameObject.SetActive(correct); Slot("confront").gameObject.SetActive(challenge);
        language = scanner.Text["tested"].Revision;
        version = target.Components.InformationVersion;
    }
}
