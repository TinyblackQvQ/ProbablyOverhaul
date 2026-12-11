using System;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Components;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.I18n;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.NewGame;

public sealed class RunEndingDefinition : FunctionDefinition
{
    public TextRef Reason { get; }
    public TextRef Description { get; }
    public HandlerSlot<Action<GameRun>> Reached { get; }

    public RunEndingDefinition(ResourceId id, TextRef reason, TextRef description = null, Action<GameRun> reached = null) : base(id)
    {
        if (id.Kind != "ending") throw new ArgumentException("Expected an ending ID.", nameof(id));
        Reason = reason ?? throw new ArgumentNullException(nameof(reason));
        Description = description;
        Reached = DefineFunction(reached ?? (static _ => { }), nameof(Reached));
    }
}

/// <summary>The ending reached by this run and any countdown still in progress.</summary>
public sealed class RunOutcome : IComponent
{
    private readonly GameRun run;
    private readonly NewGameCatalog catalog;
    private readonly Shop.ShopSession standaloneShop;
    private Shop.ShopSession Shop => run?.Shop ?? standaloneShop;
    public string Ending { get; private set; }
    public RunEndingDefinition Definition { get; private set; }
    public event Action RunEnded;

    internal RunOutcome(GameRun run, NewGameCatalog catalog)
    {
        this.run = run;
        this.catalog = catalog;
    }
    internal RunOutcome(Shop.ShopSession standaloneShop) => this.standaloneShop = standaloneShop;
    internal void SetEnding(string value)
    {
        RunEndingDefinition definition = null;
        if (value != null)
        {
            var id = value.Contains("::") ? ResourceId.Parse(value) : new ResourceId("ps", "ending", value);
            if (id.Kind != "ending") throw new ArgumentException("Invalid run ending.");
            catalog?.Endings.TryGetValue(id, out definition);
        }
        Ending = value;
        Definition = definition;
    }
    public bool TryResume(string expectedEnding)
    {
        Shop?.RequireSessionThread();
        run?.Player.RequireAccess();
        if (expectedEnding == null || Ending != expectedEnding) return false;
        SetEnding(null);
        return true;
    }
    public void FinishRun(ResourceId ending)
    {
        if (ending.Kind != "ending") throw new ArgumentException("Expected an ending ID.", nameof(ending));
        FinishRun(ending.FullId);
    }
    internal void FinishRun(string ending)
    {
        Shop?.RequireSessionThread();
        run?.Player.RequireAccess();
        if (run == null || Ending != null) return;
        SetEnding(ending ?? throw new ArgumentNullException(nameof(ending)));
        try { Definition?.Reached.Value(run); }
        finally { RunEnded?.Invoke(); }
    }

    private ResourceId? pendingEnding, endingSound;
    private double endingSeconds;
    internal event Action TimedEndingReached;
    public bool EndingPending => pendingEnding.HasValue;

    public void BeginTimedEnding(ResourceId ending, double seconds, ResourceId startSound, ResourceId finishSound)
    {
        Shop?.RequireSessionThread();
        run?.Player.RequireAccess();
        if (ending.Kind != "ending" || startSound.Kind != "sound" || finishSound.Kind != "sound" ||
            !double.IsFinite(seconds) || seconds <= 0) throw new ArgumentException("Invalid timed ending.");
        if (Ending != null || EndingPending) return;
        pendingEnding = ending;
        endingSound = finishSound;
        endingSeconds = seconds;
        Shop?.Runtime?.Events.Publish(new ItemSound(startSound));
    }

    internal void TickPendingEnding(double elapsed)
    {
        if (pendingEnding is not { } ending || (endingSeconds -= elapsed) > 0) return;
        pendingEnding = null;
        FinishRun(ending);
        Shop?.Runtime?.Events.Publish(new ItemSound(endingSound.Value));
        endingSound = null;
        TimedEndingReached?.Invoke();
    }

    internal void WritePendingEnding(JObject data)
    {
        if (pendingEnding is { } id)
            data["pendingEnding"] = new JObject { ["id"] = id.FullId, ["seconds"] = endingSeconds, ["sound"] = endingSound.Value.FullId };
    }

    internal void ReadPendingEnding(JObject data)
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
