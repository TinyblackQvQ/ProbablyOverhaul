using System;
using System.Collections.Generic;
using ProbablyOverhaul.Audio;
using ProbablyOverhaul.Dialogue;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Runtime;
using ProbablyOverhaul.Scenes;
using ProbablyOverhaul.Shop;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ProbablyOverhaul.Unity;

public class PhoneLayout
{
    public GameObject Panel, Book, NamePlate;
    public bool? DragClampIgnored { get; set; }
    public TMP_Text Number, Status, Name;
    public (GameObject Root, TMP_Text Label) Caller, Player;
    public readonly List<(Button Button, int Digit)> Keys = new();
    public readonly List<Button> Close = new();
    public readonly List<GameObject> AuthoredContacts = new();
    public readonly List<(GameObject Root, TMP_Text Label)> Choices = new();
    public Func<(GameObject Root, TMP_Text Label)> AddChoice;
    public Func<(RectTransform Root, Button Dial, TMP_Text Name, TMP_Text Status)> CreateContact;
    public Func<bool> AutoAdvance;
    public Func<float> LineDelay;
}

public class ShopPhoneWindow : IWindow, IWindowFocus, IUpdatable
{
    private readonly PhoneLayout view;
    private readonly WindowPanel panel;
    private readonly List<WindowPanel> floating = new();
    private readonly ShopSession shop;
    private readonly RectTransform layer;
    private readonly EffectsChannel sound;
    private AudioPlayback ringing;
    private readonly DialogueSession call = new();
    private WindowHost host;
    private readonly List<RectTransform> directory = new();
    private long number;
    private double remaining;
    private double callAdvanceRemaining = double.PositiveInfinity;
    private enum Phase { Ready, Dialing, Ringing, Connected }
    private Phase phase;
    internal static ResourceId Sound(string id) => new("ps", "sound", "phone/" + id);
    private static readonly ResourceId keyPress = Sound("key"), pickup = Sound("pickup"), drop = Sound("drop"), ring = Sound("ring"),
        noAnswer = Sound("no_answer"), answer = Sound("answer"), hangUp = Sound("hang_up");

    internal ShopPhoneWindow(PhoneLayout view, RectTransform layer, ShopSession shop, EffectsChannel sound)
    { this.view = view; this.layer = layer; this.shop = shop; this.sound = sound; panel = new WindowPanel(view.Panel); }

    public void Mount(WindowHost host)
    {
        this.host = host;
        panel.Mount(layer, this);
        if (view.DragClampIgnored is bool ignoreClamp)
        {
            var drag = view.Panel.GetComponent<ShopPaperDrag>() ?? view.Panel.AddComponent<ShopPaperDrag>();
            drag.Focus = () => host.Focus(this);
            drag.IgnoreClamp = ignoreClamp;
        }
        if (view.Book != null)
        {
            MountPart(view.Book);
            foreach (var contact in view.AuthoredContacts) contact.SetActive(false);
            DrawDirectory();
        }
        foreach (var key in view.Keys) WindowControls.Bind(key.Button, () => Press(key.Digit));
        foreach (var close in view.Close) WindowControls.Bind(close, () => host.Close(this));
        foreach (var part in new[] { view.Caller.Root, view.Player.Root, view.NamePlate })
            MountPart(part);
        foreach (var option in view.Choices) MountPart(option.Root);
        WindowControls.Bind(ButtonFor(view.Caller.Root), Advance);
        WindowControls.Bind(ButtonFor(view.Player.Root), Advance);
        for (int i = 0; i < view.Choices.Count; i++) BindChoice(i);
        Reset(); Draw(); sound.Play(pickup);
    }

    private void DrawDirectory()
    {
        foreach (var row in directory) { row.gameObject.SetActive(false); UnityEngine.Object.Destroy(row.gameObject); }
        directory.Clear();
        if (view.CreateContact == null) { view.Book.SetActive(false); return; }
        foreach (var contact in shop.Catalog.PhoneContacts)
        {
            if (contact.DirectoryEntry(shop) is not int days) continue;
            var row = view.CreateContact();
            directory.Add(row.Root);
            row.Name.text = contact.DirectoryName.ResolveIn(shop.Texts, shop.Text);
            var directoryId=new ProbablyOverhaul.Resources.ResourceId("ps","interface","phone_book");
            row.Status.text = shop.Texts.Bind(directoryId, days==0 ? "ready" : days==1 ? "tomorrow" : "cooldown").Format(days);
            WindowControls.Bind(row.Dial, () =>
            {
                Reset(); Draw();
                view.Number.text = contact.Number.ToString();
                if (!Connect(contact.Number, quickDial: true))
                {
                    number = contact.Number;
                    phase = Phase.Dialing; remaining = 2.25; Status("dialing");
                }
            });
        }
        view.Book.SetActive(directory.Count != 0);
    }
    private void MountPart(GameObject obj)
    {
        if (obj.transform.IsChildOf(view.Panel.transform)) return;
        var part = new WindowPanel(obj); part.Mount(layer, this); floating.Add(part);
    }
    private static Button ButtonFor(GameObject obj) => obj.GetComponent<Button>() ?? obj.AddComponent<Button>();
    private void BindChoice(int i) => WindowControls.Bind(ButtonFor(view.Choices[i].Root), () => { if (call.Choose(i) && host != null) Draw(); });
    private void Advance() { if (call.Advance() && host != null) Draw(); }
    private void Status(string key) => view.Status.text = shop.Text("UI", "ui_phone_" + key);
    private void Reset()
    {
        call.Close(); number = 0; phase = Phase.Ready;
        callAdvanceRemaining = double.PositiveInfinity;
        ringing?.Stop(); ringing = null; view.Number.text = ""; Status("ready");
    }
    private void Press(int digit)
    {
        sound.Play(keyPress);
        if (digit < 0) { Reset(); Draw(); return; }
        if (digit > 9 || phase == Phase.Connected) return;
        if (phase == Phase.Ringing) { ringing?.Stop(); ringing = null; }
        number = (number * 10 + digit) % 1000000000;
        view.Number.text = number.ToString(); Status("dialing");
        phase = Phase.Dialing; remaining = 2.25;
    }
    public void OnUpdate(double elapsedSeconds)
    {
        if (ReferenceEquals(host.Top, this))
            for (int i = 0; i <= 9; i++)
                if (Input.GetKeyDown((KeyCode)((int)KeyCode.Alpha0 + i)) || Input.GetKeyDown((KeyCode)((int)KeyCode.Keypad0 + i))) Press(i);
        if (phase == Phase.Connected)
        {
            var line = call.Current;
            if (line != null && line.Choices.Count == 0 && view.AutoAdvance != null && view.AutoAdvance())
            {
                if (double.IsPositiveInfinity(callAdvanceRemaining))
                    callAdvanceRemaining = Math.Max(0.0, view.LineDelay != null ? view.LineDelay() : 1.0);
                else if ((callAdvanceRemaining -= elapsedSeconds) <= 0)
                {
                    callAdvanceRemaining = double.PositiveInfinity;
                    Advance();
                }
            }
            else callAdvanceRemaining = double.PositiveInfinity;
            return;
        }
        if (phase != Phase.Ringing && phase != Phase.Dialing) return;
        remaining -= elapsedSeconds;
        if (remaining > 0) return;
        if (phase == Phase.Dialing)
        {
            phase = Phase.Ringing; Status("calling"); ringing = sound.Play(ring);
            remaining = UnityEngine.Random.Range(1f, 5f); return;
        }
        long dialed = number; Reset();
        if (!Connect(dialed)) { Status("no_answer"); sound.Play(noAnswer); }
    }
    private bool Connect(long dialed, bool quickDial = false)
    {
        if (!shop.Catalog.TryGetPhoneContact(dialed, out var contact) || contact.Dial(shop, quickDial) is not IConversation conversation) return false;
        if (host == null) return false;
        phase = Phase.Connected; Status("in_call"); sound.Play(answer);
        call.Open(conversation, () => { sound.Play(hangUp); Reset(); if (host != null && view.Book != null) DrawDirectory(); });
        if (host != null) Draw();
        return true;
    }
    private void Draw()
    {
        callAdvanceRemaining = double.PositiveInfinity;
        var line = call.Current;
        bool player = line?.Position == DialogueSpeakerPosition.Player;
        view.Caller.Root.SetActive(line != null && !player); view.Player.Root.SetActive(player); view.NamePlate.SetActive(line != null && !player);
        if (line != null)
        {
            Presentation.WindowUI.Text(player ? view.Player.Label : view.Caller.Label, line.Text.Resolve(shop.Text));
            view.Name.text = line.Speaker?.Resolve(shop.Text) ?? "";
        }
        int count = line?.Choices.Count ?? 0;
        while (view.Choices.Count < count && view.AddChoice != null)
        {
            var choice = view.AddChoice(); view.Choices.Add(choice); MountPart(choice.Root); BindChoice(view.Choices.Count - 1);
        }
        for (int i = 0; i < view.Choices.Count; i++)
        {
            var choice = view.Choices[i]; choice.Root.SetActive(i < count);
            if (i >= count) continue;
            choice.Label.text = line.Choices[i].Label.Resolve(shop.Text);
            ButtonFor(choice.Root).interactable = line.Choices[i].Available;
        }
    }
    public void BringToFront() { panel.Focus(); foreach (var part in floating) part.Focus(); }
    public void Unmount()
    {
        host = null; Reset(); Draw();
        foreach (var row in directory) { row.gameObject.SetActive(false); UnityEngine.Object.Destroy(row.gameObject); }
        directory.Clear();
        if (view.Book != null) view.Book.SetActive(false);
        foreach (var contact in view.AuthoredContacts) contact.SetActive(true);
        for (int i = floating.Count - 1; i >= 0; i--) floating[i].Unmount();
        if (view.Panel.TryGetComponent<ShopPaperDrag>(out var drag)) drag.Focus = null;
        floating.Clear(); panel.Unmount(); sound.Play(drop);
        foreach (var key in view.Keys) key.Button.onClick.RemoveAllListeners();
        foreach (var close in view.Close) close.onClick.RemoveAllListeners();
        ButtonFor(view.Caller.Root).onClick.RemoveAllListeners(); ButtonFor(view.Player.Root).onClick.RemoveAllListeners();
        foreach (var choice in view.Choices) ButtonFor(choice.Root).onClick.RemoveAllListeners();
    }
}
