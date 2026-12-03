using ProbablyOverhaul.Presentation;
using System;
using System.Linq;
using ProbablyOverhaul.Shop;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ProbablyOverhaul.Unity;

public sealed partial class UnityShopScene
{
    private ShopFloatingWindow documentWindow;
    private RectTransform pageSurface;
    private Button previousPage, nextPage;
    private Action<RectTransform, int> drawPage;
    private ShopWindowTarget readingTarget;
    private Scenes.IWindow paperWindow;
    private int pageNumber, pageCount;
    private long shownFunds = long.MinValue;
    private int shownDay, shownDue, shownWaiting = -2;
    private int startedTrack = -1;
    private CassettePlayback lastPlayback;
    private Audio.AudioPlayback deck;
    private float deckVolume;
    private Action stopDeckFeedback, stopTapeStorageFeedback;

    private Action ListenForCassetteChanges(ShopGrid grid)
    {
        int count = grid.PlacedCount;
        grid.LayoutChanged += Changed;
        return () => grid.LayoutChanged -= Changed;

        void Changed()
        {
            int previous = count;
            count = grid.PlacedCount;
            if (count != previous)
                Audio.Channel<Audio.EffectsChannel>().Play(count > previous ? ShopSounds.TapeInsert : ShopSounds.TapeRemove);
        }
    }

    private void MountShopPanels()
    {
        stopDeckFeedback = ListenForCassetteChanges(shop.GetGrid(ShopArea.CassetteDeck));
        stopTapeStorageFeedback = ListenForCassetteChanges(shop.GetGrid(ShopArea.CassetteStorage));
        var pages = new GameObject("Document pages", typeof(RectTransform)).GetComponent<RectTransform>();
        int pageHeight = Mathf.Clamp(Mathf.FloorToInt(root.rect.height) - 70, 150, 620);
        int pageWidth = Mathf.Min(Mathf.FloorToInt(root.rect.width) - 24, Mathf.CeilToInt(pageHeight * .86f));
        pages.sizeDelta = new Vector2(pageWidth, pageHeight + 26);
        documentWindow = new ShopFloatingWindow(windowLayer, pages, visuals, visuals.Ui("read"), CloseDocument);
        pageSurface = RegionAt(pages, "Page", 0, 0, pageWidth, pageHeight);
        previousPage = AddAction(RegionAt(pages, "Previous", 0, pageHeight + 4, 70, 22), visuals.Ui("prev"), () => DrawPage(pageNumber - 1));
        nextPage = AddAction(RegionAt(pages, "Next", pageWidth - 70, pageHeight + 4, 70, 22), visuals.Ui("next"), () => DrawPage(pageNumber + 1));
        FillRegion((RectTransform)previousPage.transform);
        FillRegion((RectTransform)nextPage.transform);
        visuals.BindRecorder?.Invoke(() => ToggleWindow(ShopWindows.Recorder));
        visuals.BindClientele?.Invoke(() => ToggleWindow(ShopWindows.Clientele));
        visuals.BindCalendar?.Invoke(() => OpenCalendar(false));
        visuals.BindCredits?.Invoke(() => OpenCalendar(true));
        visuals.BindReputation?.Invoke(() => ToggleWindow(ShopWindows.Reputation));

        visuals.BindBed?.Invoke(() =>
        {
            if (!shop.ClosedForDay) return;
            if (Windows.IsRegistered(ShopWindows.NightServices))
            {
                if (!Windows.IsOpen(ShopWindows.NightServices)) PlayItemEffect(ShopSounds.Bedroll);
                ToggleWindow(ShopWindows.NightServices);
            }
            else statusPanel.ShowMessage(visuals.Ui("unavailable"));
        });
        deckVolume = visuals.GetMusicVolume?.Invoke() ?? 1f;
        UpdateVolumeLabel(deckVolume);
    }

    private void OpenWindow(ShopFloatingWindow window)
    {
        CancelSelection();
        var size = window.Root.sizeDelta;
        window.Root.anchoredPosition = new Vector2((root.rect.width - size.x) / 2, (size.y - root.rect.height) / 2);
        Windows.Mount(window);
    }

    private void OpenPages(Items.IGameItem item, int count, Action<RectTransform, int> draw, ShopWindowTarget target)
    {
        CloseDocument();
        drawPage = draw;
        readingTarget = target;
        pageCount = count;
        documentWindow.SetTitle(item.DisplayName);
        OpenWindow(documentWindow);
        try { DrawPage(0); }
        catch { CloseDocument(); throw; }
    }

    private void DrawPage(int index)
    {
        if (readingTarget == null || !shop.CanOpenWindow(readingTarget, readOnly: true) || index < 0 || index >= pageCount) return;
        pageNumber = index;
        ClearDocumentPage();
        drawPage(pageSurface, index);
        previousPage.gameObject.SetActive(index > 0);
        nextPage.gameObject.SetActive(index + 1 < pageCount);
    }

    private void ClearDocumentPage()
    {
        foreach (Transform child in pageSurface) { child.gameObject.SetActive(false); UnityEngine.Object.Destroy(child.gameObject); }
    }

    private void CloseDocument()
    {
        if (paperWindow != null) Windows.Close(paperWindow);
        drawPage = null;
        readingTarget = null;
        documentWindow.Hide();
        ClearDocumentPage();
    }

    private void TogglePause()
    {
        CancelSelection(); HideItemHover();
        ToggleWindow(ShopWindows.Pause);
    }

    private void UpdateShopPanels(bool keyboardConsumed)
    {
        if (!keyboardConsumed && Input.GetKeyDown(KeyCode.Escape) && shop.Ending == null)
        {
            if (visuals.Pause?.CloseSettings?.Invoke() == true || Windows.CloseTop()) return;
            TogglePause();
        }
        int waiting = shop.IsShutterOpen ? shop.WaitingCustomers : -1;
        if (shownWaiting != waiting)
        {
            visuals.ShowWaiting?.Invoke(waiting < 0 ? null : waiting);
            shownWaiting = waiting;
        }
        long funds = shop.Player.Credits;
        int due = shop.GetLease()?.DueDay ?? 0;
        if (funds != shownFunds || shownDay != shop.Day || due != shownDue)
        {
            shownFunds = funds; shownDay = shop.Day; shownDue = due;
            DrawWall(funds);
            RefreshCalendar();
        }
        UpdateDeck();
        if (readingTarget != null && !shop.CanOpenWindow(readingTarget, readOnly: true)) CloseDocument();
        UpdateInventories();
    }

    private TMP_Text volumeLabel;
    private RectTransform BuildTapePanel(GridView storage)
    {
        var body = new GameObject("Cassette player", typeof(RectTransform)).GetComponent<RectTransform>();
        var row = new ShopMachinePanelRow(body, visuals);
        var cassette = AddGrid(ShopArea.CassetteDeck, "Deck grid", 1f, false, visuals.FixtureCell);
        RectTransform Part(string key) => row.Add(shop.Text("Mechanic", "mech_cassette_player_label_" + key), null, false);
        Grid(storage, Part("storage"), 0);
        Grid(cassette, Part("cassette"), 1);
        var controls = Part("controls");
        int x = 0;
        int h = 0;
        Face(controls, "previous", () => shop.Get<ShopCassettePlayer>().Step(false));
        Face(controls, "play", shop.Get<ShopCassettePlayer>().TogglePlay);
        Face(controls, "pause", shop.Get<ShopCassettePlayer>().Stop);
        Face(controls, "next", () => shop.Get<ShopCassettePlayer>().Step(true));
        row.Measure(2, x - visuals.MachineSkin.StackGap, h);
        var volume = Part("volume");
        x = h = 0;
        Face(volume, "down", () => Volume(-.05f));
        volumeLabel = WindowUI.Text(volume, visuals.Font, "", 6, 16);
        volumeLabel.alignment = TextAlignmentOptions.Center;
        volumeLabel.enableWordWrapping = false;
        var volWidth = Mathf.CeilToInt(volumeLabel.GetPreferredValues(shop.Text("Mechanic", "mech_cassette_player_vol_default")).x) + 4;
        ShopMachinePanelRow.Place(volumeLabel.rectTransform, x, 0, volWidth, h);
        x += volWidth + visuals.MachineSkin.StackGap;
        Face(volume, "up", () => Volume(.05f));
        row.Measure(3, x - visuals.MachineSkin.StackGap, h);
        row.Arrange();
        return body;

        void Grid(GridView grid, RectTransform parent, int index)
        {
            grid.Root.SetParent(parent, false);
            int size = 6 * visuals.CellSize;
            ShopMachinePanelRow.Place(grid.Root, 0, 0, size, size);
            row.Measure(index, size, size);
        }
        void Face(RectTransform parent, string id, Action click)
        {
            Sprite Art(string suffix) => visuals.Assets.GetSprite(new("ps", "sprite", "Window/elements_inner/" + id + suffix));
            var normal = Art("");
            var rect = WindowUI.Stretch(parent, id);
            int w = (int)normal.rect.width, height = (int)normal.rect.height;
            ShopMachinePanelRow.Place(rect, x, 0, w, height);
            var image = rect.gameObject.AddComponent<Image>();
            image.sprite = normal;
            var button = rect.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
            button.transition = Selectable.Transition.SpriteSwap;
            button.spriteState = new SpriteState { highlightedSprite = Art("_hl") ?? normal, pressedSprite = Art("_c") ?? normal };
            button.onClick.AddListener(() => { PlayControlClick(); click(); });
            x += w + visuals.MachineSkin.StackGap;
            h = Math.Max(height, h);
        }
    }
    private void Volume(float delta)
    {
        deckVolume = Mathf.Clamp01(deckVolume + delta);
        visuals.SetMusicVolume?.Invoke(deckVolume);
        if (deck != null) deck.Gain = deckVolume;
        UpdateVolumeLabel(deckVolume);
    }
    private void UpdateVolumeLabel(float value) => volumeLabel.text = string.Format(shop.Text("Mechanic", "mech_cassette_player_vol_value"), Mathf.RoundToInt(value * 100));

    private Image tapeFrame;
    private Items.IGameItem framedCassette;
    private int framedVersion = -1;
    private void UpdateDeck()
    {
        var player = shop.Get<ShopCassettePlayer>();
        player.Refresh();
        if (lastPlayback == CassettePlayback.Playing && player.State == CassettePlayback.Playing &&
            startedTrack == player.PlayRequest && deck?.Finished == true && !AudioListener.pause)
            player.Step(true);

        if (player.State == CassettePlayback.Playing && startedTrack != player.PlayRequest)
        {
            startedTrack = player.PlayRequest;
            deck?.Stop();
            deck = Audio.Channel<Gameplay.CassetteChannel>().Play(player.Track);
            if (deck != null) deck.Gain = deckVolume;
            if (deck == null) player.Stop();
        }
        else if (lastPlayback != player.State)
        {
            if (player.State == CassettePlayback.Paused) deck?.Pause();
            else if (player.State == CassettePlayback.Playing) deck?.Resume();
            else deck?.Stop();
        }
        var tape = player.PlayingCassette;
        var view = GetView(ShopArea.CassetteDeck);
        if (view != null && (framedVersion != view.DrawnPlacementVersion || tape != framedCassette || lastPlayback != player.State))
        {
            framedVersion=view.DrawnPlacementVersion; framedCassette=tape;
            if (tape != null && view.ItemImages.TryGetValue(tape,out var icon))
            {
                if (tapeFrame == null)
                {
                    tapeFrame = WindowUI.Image(WindowUI.Stretch(icon.rectTransform,"Current cassette"),visuals.Border,Color.white);
                    tapeFrame.type=Image.Type.Sliced; tapeFrame.fillCenter=false; tapeFrame.raycastTarget=false;
                }
                else tapeFrame.transform.SetParent(icon.transform,false);
                tapeFrame.color=new Color32(84,129,0,player.State==CassettePlayback.Paused ? (byte)115 : (byte)255);
                tapeFrame.gameObject.SetActive(true);
            }
            else if (tapeFrame != null) tapeFrame.gameObject.SetActive(false);
        }
        lastPlayback = player.State;
    }
}
