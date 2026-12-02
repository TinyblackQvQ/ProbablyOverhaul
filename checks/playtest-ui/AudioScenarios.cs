using System.Collections;
using System.Collections.Generic;
using System.Linq;
using ProbablyOverhaul.Agriculture;
using ProbablyOverhaul.Audio;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Shop;
using ProbablyOverhaul.Unity;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ProbablyOverhaul.InputChecks;

internal sealed partial class InputScenarios
{
    // Observe the channel after ordinary scene binding and voice creation. No replacement audio assets.
    private sealed class ObservedEffects : EffectsChannel
    {
        internal readonly List<AudioClip> Played = new();
        internal ObservedEffects(AudioSystem system) : base(system) { }

        public override AudioPlayback Play(AudioCue cue, Transition? prevEnd = null, Transition? play = null)
        {
            var voice = base.Play(cue, prevEnd, play);
            if (voice != null && cue?.Clip != null) Played.Add(cue.Clip);
            return voice;
        }
    }

    internal static void ObserveSounds(RegistrationPlan plan) => plan.OnRegister(BuiltInFlows.Audio,
        writer => writer.RegisterChannel<EffectsChannel>(EffectsChannel.Id, system => new ObservedEffects(system)));

    private IEnumerator ShopAndMachineAudio()
    {
        var events = ((ObservedEffects)Scene.Audio.Channel<EffectsChannel>()).Played;
        Check(Object.FindObjectsOfType<AudioListener>().Any(listener => listener.isActiveAndEnabled),
            "shop effects have an enabled Unity audio listener");
        var artwork = EmporiumAudioPlayer.Instance;
        var pointerEvent = new PointerEventData(EventSystem.current);
        var tablet = Object.FindObjectOfType<StoreTablet>(true);
        events.Clear();
        ExecuteEvents.Execute(tablet.gameObject, pointerEvent, ExecuteEvents.pointerClickHandler);
        Check(Scene.Windows.IsOpen(ShopWindows.Trade) && events.Count(clip => clip == artwork.audioButton3.clip) == 1,
            "tablet fixture opens with its authored audioButton3 clip");
        ExecuteEvents.Execute(tablet.gameObject, pointerEvent, ExecuteEvents.pointerClickHandler);
        Check(!Scene.Windows.IsOpen(ShopWindows.Trade) && events.Count(clip => clip == artwork.audioButton4.clip) == 1,
            "tablet fixture closes with its authored audioButton4 clip");

        var shop = Scene.Session;
        using var feeder = Item("livestock_feed_dispenser");
        Check(shop.Counter.PlaceInFirstSpace(feeder), "place feed dispenser for audio input");
        Scene.DoubleClickItem(new ShopWindowTarget(ShopArea.Counter, feeder), null);
        yield return null;
        var label = shop.Text("Mechanic", "mech_blender_btn_start");
        var blend = Scene.WindowRoot.GetComponentsInChildren<Button>().Single(button =>
            button.GetComponentInChildren<TMP_Text>()?.text == label);
        var directory = Object.FindObjectsOfType<AudioDirectory>(true).First(dir => dir.HasAudioClip("blender"));
        var click = directory.GetAudioClip("interface_click");
        var motor = directory.GetAudioClip("blender");
        events.Clear();
        yield return pointer.Click(blend);
        Check(events.Count(c => c == click) == 1 && !events.Contains(motor),
            "empty feed dispenser button plays one control click and leaves motor silent");
        var feed = Item("industrial_fish_feed");
        Check(feeder.Storage.TryPutItem(feed, 0), "place feed in dispenser intake");
        events.Clear();
        yield return pointer.Click(blend);
        Check(feeder.Get<LivestockFeedDispenser>().Total > 0 && events.Count(c => c == motor) == 1 &&
            events.Count(c => c == click) == 1, "feed dispenser button blends and plays both authored clips once");
        Scene.DoubleClickItem(new ShopWindowTarget(ShopArea.Counter, feeder), null);
        yield return null;
    }
}
