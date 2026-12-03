using System;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.Shop;

public sealed partial class ShopSession
{
    private ResourceId? pendingEnding, endingSound;
    private double endingSeconds;
    internal event Action TimedEndingReached;
    public bool EndingPending => pendingEnding.HasValue;

    public void BeginTimedEnding(ResourceId ending, double seconds, ResourceId startSound, ResourceId finishSound)
    {
        RequireSessionThread();
        if (ending.Kind != "ending" || startSound.Kind != "sound" || finishSound.Kind != "sound" ||
            !double.IsFinite(seconds) || seconds <= 0) throw new ArgumentException("Invalid timed ending.");
        if (Ending != null || EndingPending) return;
        pendingEnding = ending;
        endingSound = finishSound;
        endingSeconds = seconds;
        runtime?.Events.Publish(new ItemSound(startSound));
    }

    private void TickPendingEnding(double elapsed)
    {
        if (pendingEnding is not { } ending || (endingSeconds -= elapsed) > 0) return;
        pendingEnding = null;
        FinishRun(ending);
        runtime?.Events.Publish(new ItemSound(endingSound.Value));
        endingSound = null;
        TimedEndingReached?.Invoke();
    }

    private void WritePendingEnding(JObject data)
    {
        if (pendingEnding is { } id)
            data["pendingEnding"] = new JObject { ["id"] = id.FullId, ["seconds"] = endingSeconds, ["sound"] = endingSound.Value.FullId };
    }

    private void ReadPendingEnding(JObject data)
    {
        pendingEnding = endingSound = null;
        if (data["pendingEnding"] is not JObject state) return;
        var ending = ResourceId.Parse(state.Value<string>("id"));
        var sound = ResourceId.Parse(state.Value<string>("sound"));
        double seconds = (double)state["seconds"];
        if (ending.Kind != "ending" || sound.Kind != "sound" || !double.IsFinite(seconds) || seconds <= 0)
            throw new ArgumentException("Invalid pending ending.");
        pendingEnding = ending;
        endingSound = sound;
        endingSeconds = seconds;
    }
}
