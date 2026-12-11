using System;
using System.Collections.Generic;
using System.Linq;
using ProbablyOverhaul.Audio;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.I18n;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Machines;
using ProbablyOverhaul.Presentation;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Scenes;
using ProbablyOverhaul.Shop;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace ProbablyOverhaul.Unity;

internal sealed class StorageCoordinatorWindow : IWindow, IWindowFocus, IPositionedWindow, ILanguageRoot
{
    private readonly IGameItem owner;
    private readonly IStorageCoordinator model;
    private readonly IReadOnlyDictionary<string,TextRef> labels;
    private UnityShopScene scene;
    private PaperFormControls art;
    private RectTransform list;
    private ScrollRect scroll;
    private TMP_Text title, description, status, addCaption;
    private Button add;
    private IDisposable language, pickHandle;
    private StoragePreset picking, capturing;
    private IGameItem lastHover;
    private int lastVersion;
    private ItemPossession lastPossession;
    private bool lastLocked;
    private string lastHint;
    internal int TextEditedFrame { get; private set; } = -1;
    internal bool IsPicking => picking != null;
    private static KeyCode[] keyboardKeys;
    public RectTransform Surface { get; private set; }

    private StorageCoordinatorWindow(IGameItem item,IReadOnlyDictionary<string,TextRef> labels)
    {
        owner = item;
        model = item.Get<IStorageCoordinator>();
        this.labels = labels;
    }
    internal static ItemWindowBuilder Bind(TextCatalog catalog)
    {
        string[] fields =
        {
            "title", "empty", "new_preset", "new_preset_tooltip", "default_name", "name_field", "no_key",
            "add", "stop", "add_tooltip", "key_tooltip", "delete_tooltip", "chip_tooltip", "missing", "missing_tooltip",
            "press_key", "capture_start", "key_refused", "pick_start", "hint_idle", "hint_click_add", "hint_cant_add", "hint_already"
        };
        var labels = fields.ToDictionary(field => field,field => catalog.Bind(StorageCoordinator.TextId,field));
        return item => new ItemHostedWindow(new StorageCoordinatorWindow(item,labels)) { OpenBesideItem = false };
    }

    public void Mount(WindowHost host)
    {
        scene = (UnityShopScene)host.Scene;
        var previous = scene.CoordinatorEditor;
        Vector2? position = previous?.Surface.anchoredPosition;
        if (previous != null) host.Close(previous);
        scene.CoordinatorEditor = this;
        art = scene.PaperForm;
        var form = art.Create(host,this,new Vector2(760,440));
        Surface = form.Surface;
        if (position.HasValue) Surface.anchoredPosition = position.Value;
        title = form.Title;
        var header = PaperFormControls.Row(form.Body,"Preset controls",4,TextAnchor.MiddleLeft);
        description = art.AddLabel(header);
        PaperFormControls.Space(header);
        add = art.AddButton(header,"",() =>
        {
            model.AddPreset(Text("default_name",model.Presets.Count + 1));
            FillList();
        },out addCaption);
        Hint(add,()=>Text("new_preset_tooltip"));
        status = art.AddLabel(form.Body);
        status.text = "A";
        PaperFormControls.Size(status.rectTransform).minHeight = Height(status.rectTransform,24);
        status.text = "";
        scroll = art.AddScroll(form.Body,300);
        list = scroll.content;
        language = scene.Session.Texts.MountRoot(this);
        if (owner.TryGet<IItemInteractionSounds>(out var sounds)) Play(sounds.Open);
    }

    private string Text(string field,params object[] args)
    {
        var text = labels[field];
        return args.Length == 0 ? text.Value : text.Format(args);
    }
    private void Play(ResourceId? sound)
    {
        if (sound.HasValue) scene.Audio.Channel<EffectsChannel>().Play(sound.Value);
    }
    private string KeyName(KeyCode key) => StoragePreset.KeyName(key,()=>Text("no_key"));
    private void Hint(Component control,Func<string> text)
    {
        var hover = control.gameObject.AddComponent<ShopControlHover>();
        hover.Enter = () => scene.SetControlHint(text());
        hover.Exit = () => scene.SetControlHint(null);
    }
    private static float Height(RectTransform rect,float alternate)
    {
        LayoutRebuilder.ForceRebuildLayoutImmediate(rect);
        float height = LayoutUtility.GetPreferredHeight(rect);
        return height > 0 ? height : alternate;
    }
    private void ButtonSize(Button button,float height,float widthScale)
    {
        var rect = (RectTransform)button.transform;
        var size = PaperFormControls.Size(rect);
        size.preferredHeight = height;
        size.preferredWidth = art.PreferredButtonWidth;
        LayoutRebuilder.ForceRebuildLayoutImmediate(rect);
        float width = LayoutUtility.GetPreferredWidth(rect);
        if (width <= 0) width = LayoutUtility.GetMinWidth(rect);
        if (width > 0) size.preferredWidth = width * widthScale;
    }
    void ILanguageRoot.OnLanguageChanged(LanguageChange _)
    {
        PaperFormControls.RefreshFont(art.Frame,"title",title);
        PaperFormControls.RefreshFont(art.Label,"text",description);
        PaperFormControls.RefreshFont(art.Label,"text",status);
        PaperFormControls.RefreshFont(art.Button,"text",addCaption);
        title.text = Text("title");
        description.text = owner.Description;
        addCaption.text = Text("new_preset");
        ButtonSize(add,32,1.4f);
        WriteModeStatus();
        FillList();
    }
    private void FillList()
    {
        lastHint = null;
        scene.SetControlHint(null);
        float position = scroll.verticalNormalizedPosition;
        for (int i=list.childCount-1;i>=0;i--)
        {
            var child = list.GetChild(i);
            child.gameObject.SetActive(false);
            Object.Destroy(child.gameObject);
        }
        if (model.Presets.Count == 0) art.AddLabel(list).text = Text("empty");
        for (int i=0; i<model.Presets.Count; i++)
        {
            var preset = model.Presets[i];
            if (i > 0) PaperFormControls.Size(WindowUI.Box(list,"Preset spacing",0,0,0,14)).preferredHeight = 14;
            var group = PaperFormControls.Group<VerticalLayoutGroup>(list,"Preset",4,TextAnchor.UpperLeft);
            var row = PaperFormControls.Row(group,"Preset settings",6,TextAnchor.MiddleLeft);
            var field = art.AddInput(row,preset.Name,Text("name_field"));
            var size = PaperFormControls.Size((RectTransform)field.transform);
            size.minWidth = size.preferredWidth = 180;
            size.flexibleWidth = 0;
            field.onEndEdit.AddListener(value =>
            {
                if (!Surface || !field.gameObject.activeInHierarchy) return;
                if (Input.anyKeyDown) TextEditedFrame = Time.frameCount;
                if (!string.IsNullOrWhiteSpace(value)) model.Rename(preset,value.Trim());
                field.SetTextWithoutNotify(preset.Name);
                lastHint = null;
                WriteModeStatus();
            });
            float height = Height((RectTransform)field.transform,32);
            PaperFormControls.Size((RectTransform)add.transform).preferredHeight = height;
            var select = art.AddButton(row,Text(preset == picking ? "stop" : "add"),() => StartPicking(preset),out _);
            Hint(select,()=>Text("add_tooltip"));
            ButtonSize(select,height,1.5f);
            var key = art.AddButton(row,preset == capturing ? Text("press_key") : KeyName(preset.Key),
                () => StartCapturing(preset),out _);
            Hint(key,()=>Text("key_tooltip"));
            ButtonSize(key,height,1.5f);
            PaperFormControls.Space(row);
            var remove = art.AddRemove(row,() =>
            {
                if (picking == preset || capturing == preset) StopModes();
                model.RemovePreset(preset);
                FillList();
            });
            Hint(remove,()=>Text("delete_tooltip"));
            var face = (RectTransform)remove.transform;
            var removeSize = PaperFormControls.Size(face);
            removeSize.preferredWidth = height * (face.sizeDelta.y > 0 ? face.sizeDelta.x/face.sizeDelta.y : 1);
            removeSize.preferredHeight = height;
            remove.image.preserveAspect = true;
            if (preset.Items.Count != 0) Chips(group,preset);
        }
        LayoutRebuilder.ForceRebuildLayoutImmediate(Surface);
        scroll.verticalNormalizedPosition = position;
    }

    private void Chips(RectTransform group,StoragePreset preset)
    {
        var grid = WindowUI.Box(group,"Assigned items",0,0,0,0);
        var layout = grid.gameObject.AddComponent<GridLayoutGroup>();
        layout.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
        layout.constraintCount = 4;
        layout.cellSize = new Vector2(170,124);
        layout.spacing = new Vector2(4,4);
        foreach (var binding in preset.Items)
        {
            var target = binding.Item;
            bool exists = target?.Lifecycle == ItemLifecycle.Alive && scene.Session.Player.HeldItems.Contains(target);
            string name = exists ? target.DisplayName : Text("missing");
            var chip = PaperFormControls.Group<VerticalLayoutGroup>(grid,"Assigned item",2,TextAnchor.MiddleCenter);
            chip.GetComponent<VerticalLayoutGroup>().padding = new RectOffset(4,4,4,4);
            var button = WindowUI.Button(WindowUI.Image(chip,null,Color.white),() => { model.RemoveItem(preset,binding); FillList(); });
            button.transition = Selectable.Transition.ColorTint;
            var colors = button.colors;
            colors.normalColor = colors.disabledColor = colors.selectedColor = new Color(1,1,1,.1f);
            colors.highlightedColor = new Color(1,1,1,.28f);
            colors.pressedColor = new Color(1,1,1,.45f);
            button.colors = colors;
            Hint(button,()=>exists ? Text("chip_tooltip",name) : Text("missing_tooltip"));
            var rect = WindowUI.Box(chip,"Item icon",0,0,48,48);
            var sprite = exists ? scene.ViewResources.SpriteFor(target) : null;
            var image = WindowUI.Image(rect,sprite,sprite ? Color.white : new Color(1,1,1,.15f));
            image.preserveAspect = true;
            var size = PaperFormControls.Size(rect);
            size.preferredWidth = size.preferredHeight = 48;
            art.AddLabel(chip).text = name;
        }
    }

    private void StartPicking(StoragePreset preset)
    {
        bool wasPicking = picking == preset;
        StopModes();
        if (!wasPicking)
        {
            picking = preset;
            pickHandle = scene.Session.PickItems(owner,Pick,() =>
            {
                pickHandle = null;
                if (picking == null) return;
                picking = null;
                if (Surface) { WriteModeStatus(); FillList(); }
            });
        }
        WriteModeStatus();
        FillList();
    }

    private void StartCapturing(StoragePreset preset)
    {
        bool wasCapturing = capturing == preset;
        StopModes();
        if (!wasCapturing) capturing = preset;
        WriteModeStatus();
        FillList();
    }

    private void StopModes()
    {
        capturing = null;
        picking = null;
        pickHandle?.Dispose();
        pickHandle = null;
        lastHint = null;
    }
    internal bool CancelMode()
    {
        if (picking == null && capturing == null) return false;
        StopModes();
        WriteModeStatus();
        FillList();
        return true;
    }
    private void WriteModeStatus()
    {
        status.color = description.color;
        status.text = picking != null ? Text("pick_start",picking.Name)
            : capturing != null ? Text("capture_start",capturing.Name) : "";
    }
    private void Pick(IGameItem item)
    {
        var result = scene.CoordinatorPick(owner,picking,item,true);
        if (result == StoragePickResult.Available)
        {
            FillList();
            status.text = Text("pick_start",picking.Name);
            status.color = art.Accepted;
            Play(ShopSounds.PanelClose);
        }
        else if (result != StoragePickResult.Idle)
        {
            status.text = PickHint(item,result);
            status.color = art.Rejected;
            Play(SupplyCrates.WrongCardSound);
        }
    }
    private string PickHint(IGameItem item,StoragePickResult verdict) => item == null ? Text("hint_idle",picking.Name) : verdict switch
    {
        StoragePickResult.Available => Text("hint_click_add",item.DisplayName,picking.Name),
        StoragePickResult.Duplicate => Text("hint_already",item.DisplayName,picking.Name),
        StoragePickResult.Unavailable => Text("hint_cant_add",item.DisplayName,picking.Name),
        _ => Text("hint_idle",picking.Name)
    };
    internal bool TryPickHint(IGameItem item,out string text)
    {
        text = null;
        if (picking == null) return false;
        var possession = item?.Components.Possession;
        int version = item?.Components.InformationVersion ?? 0;
        bool locked = item?.Storage is ILockableStorage { IsLocked: true };
        if (lastHint == null || lastHover != item || lastVersion != version || lastPossession != possession || lastLocked != locked)
        {
            lastHover = item;
            lastPossession = possession;
            lastVersion = version;
            lastLocked = locked;
            lastHint = PickHint(item,scene.CoordinatorPick(owner,picking,item,false));
        }
        text = lastHint;
        return true;
    }
    internal bool CaptureKeyboard()
    {
        if (picking == null && capturing == null) return false;
        if (Input.GetKeyDown(KeyCode.Escape)) return CancelMode();
        if (capturing == null) return true;
        keyboardKeys ??= ((KeyCode[])Enum.GetValues(typeof(KeyCode)))
            .Where(k => k != KeyCode.None && (k < KeyCode.Mouse0 || k is >= KeyCode.Mouse3 and <= KeyCode.Mouse6))
            .Distinct().ToArray();
        foreach (var key in keyboardKeys)
        {
            if (!Input.GetKeyDown(key)) continue;
            AssignKey(key);
            break;
        }
        return true;
    }
    internal void AssignKey(KeyCode key)
    {
        if (capturing == null) return;
        var view = scene.ViewResources;
        if (StoragePreset.CanAssign(key, view.DeveloperToolsEnabled?.Invoke() == true, view.ProductionStore?.Invoke() != false) &&
            model.TrySetKey(capturing,key))
        {
            Play(ShopSounds.PanelClose);
            CancelMode();
        }
        else
        {
            status.text = Text("key_refused",KeyName(key));
            status.color = art.Rejected;
            Play(SupplyCrates.WrongCardSound);
        }
    }
    public void BringToFront() => Surface.SetAsLastSibling();
    public void Unmount()
    {
        if (scene != null && scene.CoordinatorEditor == this) scene.CoordinatorEditor = null;
        var root = Surface;
        Surface = null;
        StopModes();
        language?.Dispose();
        if (scene != null)
        {
            scene.SetControlHint(null);
            if (owner.Lifecycle == ItemLifecycle.Alive && owner.TryGet<IItemInteractionSounds>(out var sounds)) Play(sounds.Close);
        }
        if (root) { root.gameObject.SetActive(false); Object.Destroy(root.gameObject); }
    }
}

public partial class UnityShopScene
{
    internal StorageCoordinatorWindow CoordinatorEditor { get; set; }
    private int secondaryConsumedFrame = -1;
    private bool consumeSecondaryRelease;
    internal bool CancelSecondaryAction()
    {
        if (consumeSecondaryRelease || secondaryConsumedFrame == Time.frameCount) return true;
        if (CoordinatorEditor?.CancelMode() == true)
        {
            secondaryConsumedFrame = Time.frameCount;
            return true;
        }
        return ClearQuickTool();
    }
    private bool HandleWindowKeyboard()
    {
        if (consumeSecondaryRelease && Input.GetMouseButtonUp(1))
        {
            consumeSecondaryRelease = false;
            secondaryConsumedFrame = Time.frameCount;
            return true;
        }
        if (!Input.anyKeyDown) return false;
        if (CoordinatorEditor?.TextEditedFrame == Time.frameCount) return true;
        if (CoordinatorEditor != null && visuals.SecondaryPressed?.Invoke() == true && CoordinatorEditor.CancelMode())
        {
            secondaryConsumedFrame = Time.frameCount;
            consumeSecondaryRelease = Input.GetMouseButtonDown(1);
            return true;
        }
        var selectedControl = UnityEngine.EventSystems.EventSystem.current != null
            ? UnityEngine.EventSystems.EventSystem.current.currentSelectedGameObject : null;
        if (selectedControl != null && selectedControl.GetComponent<TMP_InputField>() is {isFocused:true})
            return true;
        if (CoordinatorEditor?.CaptureKeyboard() == true) return true;
        return HandleStorageHotkeys();
    }
}
