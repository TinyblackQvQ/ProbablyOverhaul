using ProbablyOverhaul.NewGame;
using ProbablyOverhaul.Players;
using ProbablyOverhaul.Presentation;
using System;
using System.Linq;
using ProbablyOverhaul.Shop;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ProbablyOverhaul.Unity;

public partial class UnityShopScene
{
    private ShopFloatingWindow documentWindow;
    private PageBookWindow pageBookWindow;
    private CustomBookWindow customBookWindow;
    private RectTransform pageSurface;
    private Button previousPage, nextPage;
    private Action<RectTransform, int> drawPage;
    private ShopWindowTarget readingTarget;
    private bool readingReadOnly;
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
            if (!shop.Get<ShopStorefront>().ClosedForDay) return;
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

    private void OpenPages(Items.IGameItem item, ItemPageWindow pages, ShopWindowTarget target)
    {
        CloseDocument();
        drawPage = pages.Draw;
        readingTarget = target;
        readingReadOnly = pages.ReadOnly;
        pageCount = pages.PageCount;
        if (pages.CustomFrame)
        {
            customBookWindow = new CustomBookWindow(this, pages, target);
            Windows.Mount(customBookWindow);
            return;
        }
        if (visuals.PageHost != null)
        {
            pageBookWindow = new PageBookWindow(this, pages, target);
            Windows.Mount(pageBookWindow);
            return;
        }
        documentWindow.SetTitle(item.DisplayName);
        OpenWindow(documentWindow);
        try { DrawPage(0); }
        catch { CloseDocument(); throw; }
    }

    private RectTransform ActivePagePlacementSurface => customBookWindow?.Surface ?? pageBookWindow?.Surface ?? documentWindow?.Root;

    private sealed class CustomBookWindow : Scenes.IWindow, Scenes.IWindowFocus, Presentation.IPositionedWindow
    {
        private readonly UnityShopScene scene;
        private readonly int pageCount;
        private readonly Action<RectTransform, int> drawPage;
        private readonly ShopWindowTarget readingTarget;
        private readonly bool readOnly;
        private RectTransform surface, pageBody;
        private Button previous, next, close;
        private int page;
        public RectTransform Surface => surface;

        internal CustomBookWindow(UnityShopScene scene, ItemPageWindow pages, ShopWindowTarget readingTarget)
        {
            this.scene = scene;
            pageCount = pages.PageCount;
            drawPage = pages.Draw;
            this.readingTarget = readingTarget;
            readOnly = pages.ReadOnly;
        }

        public void Mount(Scenes.WindowHost host)
        {
            int height = Mathf.Clamp(Mathf.FloorToInt(scene.root.rect.height) - 44, 240, 620);
            int width = Mathf.RoundToInt(height * (314f / 402f));
            surface = new GameObject("Custom paper book", typeof(RectTransform)).GetComponent<RectTransform>();
            surface.SetParent(scene.WindowRoot, false);
            surface.anchorMin = surface.anchorMax = new Vector2(0.5f, 0.5f);
            surface.pivot = new Vector2(0.5f, 0.5f);
            surface.sizeDelta = new Vector2(width, height);
            surface.anchoredPosition = Vector2.zero;

            WindowInput.BindSurface(surface, this);
            surface.gameObject.AddComponent<ShopPaperDrag>().Focus = () => host.Focus(this);
            surface.gameObject.AddComponent<MenuCancel>().Callback = () => host.Close(this);

            pageBody = WindowUI.Stretch(surface, "Book content");

            float sx = width / 314f, sy = height / 402f;
            if (pageCount > 1)
            {
                previous = BuildPageArrow("Previous page", "<", 27 * sx, 373 * sy, 25 * sx, 19 * sy, () => Show(page - 1, true));
                next = BuildPageArrow("Next page", ">", 264 * sx, 373 * sy, 25 * sx, 19 * sy, () => Show(page + 1, true));
            }

            var closeBox = WindowUI.Box(surface, "Close", width - 20, 4, 16, 16);
            var closeImg = WindowUI.Image(closeBox, scene.visuals.WindowClose, Color.white);
            closeImg.raycastTarget = true;
            close = closeImg.gameObject.AddComponent<Button>();
            close.targetGraphic = closeImg;
            close.transition = scene.visuals.WindowCloseHover != null ? Selectable.Transition.SpriteSwap : Selectable.Transition.ColorTint;
            if (scene.visuals.WindowCloseHover != null)
                close.spriteState = new SpriteState
                {
                    highlightedSprite = scene.visuals.WindowCloseHover,
                    selectedSprite = scene.visuals.WindowCloseHover,
                    pressedSprite = scene.visuals.WindowClosePressed
                };
            close.onClick.AddListener(() => host.Close(this));

            Show(0, false);
            scene.Audio.Channel<Audio.EffectsChannel>().Play(ShopDocumentWindow.Pickup);
        }

        private Button BuildPageArrow(string name, string caption, float x, float y, float w, float h, Action onClick)
        {
            var box = WindowUI.Box(surface, name, x, y, w, h);
            var bg = WindowUI.Image(box, null, new Color32(86, 67, 81, 255));
            bg.raycastTarget = true;
            var btn = WindowUI.Button(bg, onClick);
            var lbl = WindowUI.Label(WindowUI.Stretch(box, "Label"), WindowUI.ResolveFont(), Mathf.Max(8f, h * 0.55f), TextAlignmentOptions.Center);
            lbl.color = new Color32(243, 237, 220, 255);
            lbl.raycastTarget = false;
            lbl.text = caption;
            return btn;
        }

        private void Show(int index, bool sound)
        {
            if (!scene.shop.Get<ShopItemActions>().CanOpenWindow(readingTarget, readOnly) || index < 0 || index >= pageCount) return;
            page = index;
            for (int i = pageBody.childCount - 1; i >= 0; i--)
            {
                var child = pageBody.GetChild(i).gameObject;
                child.SetActive(false);
                UnityEngine.Object.Destroy(child);
            }
            drawPage(pageBody, page);
            if (previous != null)
            {
                previous.gameObject.SetActive(pageCount > 1 && page > 0);
                previous.transform.SetAsLastSibling();
            }
            if (next != null)
            {
                next.gameObject.SetActive(pageCount > 1 && page + 1 < pageCount);
                next.transform.SetAsLastSibling();
            }
            close?.transform.SetAsLastSibling();
            if (sound) scene.Audio.Channel<Audio.EffectsChannel>().Play(ShopDocumentWindow.Flip);
        }

        public void BringToFront() => surface?.SetAsLastSibling();

        public void Unmount()
        {
            if (ReferenceEquals(scene.customBookWindow, this))
            {
                scene.customBookWindow = null;
                scene.readingTarget = null;
                scene.readingReadOnly = false;
                scene.drawPage = null;
            }
            if (previous != null) previous.onClick.RemoveAllListeners();
            if (next != null) next.onClick.RemoveAllListeners();
            if (close != null) close.onClick.RemoveAllListeners();
            if (surface != null)
            {
                surface.gameObject.SetActive(false);
                UnityEngine.Object.Destroy(surface.gameObject);
            }
            surface = null;
            scene.Audio.Channel<Audio.EffectsChannel>().Play(ShopDocumentWindow.Drop);
        }
    }

    private sealed class PageBookWindow : Scenes.IWindow, Scenes.IWindowFocus, IPositionedWindow
    {
        private readonly UnityShopScene scene;
        private readonly int pageCount;
        private readonly Action<RectTransform, int> drawPage;
        private readonly ShopWindowTarget readingTarget;
        private readonly bool readOnly;
        private RectTransform[] parts;
        private RectTransform surface;
        private Button left, right;
        private TMP_Text indicator;
        private int page;
        public RectTransform Surface => parts?[0];

        internal PageBookWindow(UnityShopScene scene, ItemPageWindow pages, ShopWindowTarget readingTarget)
        {
            this.scene = scene;
            pageCount = pages.PageCount;
            drawPage = pages.Draw;
            this.readingTarget = readingTarget;
            readOnly = pages.ReadOnly;
        }

        public void Mount(Scenes.WindowHost host)
        {
            var skin = scene.visuals.PageHost;
            parts = skin.Build(scene.WindowRoot);
            var paper = Surface.gameObject.AddComponent<PaperWindowLayout>();
            paper.Bind(Surface, scene.WindowRoot, 1920);
            WindowInput.BindSurface(Surface, this);
            Surface.gameObject.AddComponent<ShopPaperDrag>().Focus = () => host.Focus(this);

            Button BindBtn(RectTransform targetRect, Action click)
            {
                if (targetRect == null) return null;
                var img = targetRect.GetComponent<Image>() ?? WindowUI.Image(targetRect, null, Color.clear);
                img.raycastTarget = true;
                var existing = targetRect.GetComponent<Button>();
                if (existing != null)
                {
                    existing.targetGraphic = img;
                    existing.onClick.RemoveAllListeners();
                    existing.onClick.AddListener(() => click());
                    return existing;
                }
                return WindowUI.Button(img, click);
            }

            var close = skin.Slots.ContainsKey("close") ? skin.Slot(parts, "close") : Surface.Find("CloseButton") as RectTransform;
            BindBtn(close, () => host.Close(this));
            if (Surface.Find("WindowButton") is RectTransform resize)
            {
                int step = 0;
                BindBtn(resize, () => paper.SetZoom((++step % 3) switch { 1 => .75f, 2 => .5f, _ => 1f }));
            }

            surface = skin.Slots.ContainsKey("book") ? skin.Slot(parts, "book") : Surface;
            surface.gameObject.SetActive(true);
            left = skin.Slots.ContainsKey("left") ? BindBtn(skin.Slot(parts, "left"), () => Show(page - 1, true)) : null;
            right = skin.Slots.ContainsKey("right") ? BindBtn(skin.Slot(parts, "right"), () => Show(page + 1, true)) : null;
            indicator = skin.Slots.ContainsKey("page") ? skin.Slot(parts, "page").GetComponent<TMP_Text>() : null;
            if (indicator != null) indicator.font = scene.visuals.Font;

            if (left != null) left.transform.SetAsLastSibling();
            if (right != null) right.transform.SetAsLastSibling();

            LayoutRebuilder.ForceRebuildLayoutImmediate(Surface);
            Show(0, false);
            scene.Audio.Channel<Audio.EffectsChannel>().Play(ShopDocumentWindow.Pickup);
        }

        private void Show(int index, bool sound)
        {
            if (!scene.shop.Get<ShopItemActions>().CanOpenWindow(readingTarget, readOnly) || index < 0 || index >= pageCount) return;
            page = index;
            for (int i = surface.childCount - 1; i >= 0; i--)
            {
                var child = surface.GetChild(i).gameObject;
                child.SetActive(false);
                UnityEngine.Object.Destroy(child);
            }
            drawPage(surface, page);
            if (left != null) left.gameObject.SetActive(pageCount > 1 && page > 0);
            if (right != null) right.gameObject.SetActive(pageCount > 1 && page + 1 < pageCount);
            if (indicator != null)
            {
                indicator.gameObject.SetActive(pageCount > 1);
                if (pageCount > 1)
                    indicator.text = string.Format(scene.shop.Text("UI", "ui_page_indicator"), page + 1, pageCount);
            }
            if (sound) scene.Audio.Channel<Audio.EffectsChannel>().Play(ShopDocumentWindow.Flip);
        }

        public void BringToFront() => Surface?.SetAsLastSibling();

        public void Unmount()
        {
            if (ReferenceEquals(scene.pageBookWindow, this))
            {
                scene.pageBookWindow = null;
                scene.readingTarget = null;
                scene.readingReadOnly = false;
                scene.drawPage = null;
            }
            if (left != null) left.onClick.RemoveAllListeners();
            if (right != null) right.onClick.RemoveAllListeners();
            if (Surface != null)
            {
                Surface.gameObject.SetActive(false);
                UnityEngine.Object.Destroy(Surface.gameObject);
            }
            parts = null;
            scene.Audio.Channel<Audio.EffectsChannel>().Play(ShopDocumentWindow.Drop);
        }
    }

    private void DrawPage(int index)
    {
        if (readingTarget == null || !shop.Get<ShopItemActions>().CanOpenWindow(readingTarget, readingReadOnly) || index < 0 || index >= pageCount) return;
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
        if (pageBookWindow != null) Windows.Close(pageBookWindow);
        if (customBookWindow != null) Windows.Close(customBookWindow);
        drawPage = null;
        readingTarget = null;
        readingReadOnly = false;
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
        if (!keyboardConsumed && Input.GetKeyDown(KeyCode.Escape) && shop.Get<RunOutcome>().Ending == null)
        {
            if (visuals.Pause?.CloseSettings?.Invoke() == true || Windows.CloseTop()) return;
            TogglePause();
        }
        int waiting = shop.Get<ShopStorefront>().IsShutterOpen ? shop.Get<ShopVisitQueue>().Count : -1;
        if (shownWaiting != waiting)
        {
            visuals.ShowWaiting?.Invoke(waiting < 0 ? null : waiting);
            shownWaiting = waiting;
        }
        long funds = shop.Player.Get<IPlayerWallet>().Balance;
        int due = shop.GetLease()?.DueDay ?? 0;
        if (funds != shownFunds || shownDay != shop.Day || due != shownDue)
        {
            shownFunds = funds; shownDay = shop.Day; shownDue = due;
            DrawWall(funds);
            RefreshCalendar();
        }
        UpdateDeck();
        if (readingTarget != null && !shop.Get<ShopItemActions>().CanOpenWindow(readingTarget, readingReadOnly)) CloseDocument();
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
    private bool deckSuspended;
    private void UpdateDeck()
    {
        var player = shop.Get<ShopCassettePlayer>();
        player.Refresh();
        bool suspended = Audio.Channel<Audio.BackgroundChannel>().IsPlayingOtherThan(Gameplay.GameAudio.Shop);
        if (suspended != deckSuspended)
        {
            deckSuspended = suspended;
            if (suspended) deck?.Pause();
            else if (player.State == CassettePlayback.Playing && startedTrack == player.PlayRequest) deck?.Resume();
        }
        if (suspended)
        {
            UpdateTapeFrame(player);
            return;
        }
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
        UpdateTapeFrame(player);
        lastPlayback = player.State;
    }
    private void UpdateTapeFrame(ShopCassettePlayer player)
    {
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
    }
}
