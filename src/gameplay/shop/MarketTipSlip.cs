using System;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Gameplay;
using ProbablyOverhaul.I18n;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.Shop;

/// <summary>Issues a dated tip on a physical document using the event's localized title.</summary>
public interface IMarketTipSlip : IItemComponent
{
    TextRef EventTitle { get; }
    int DaysUntilStart { get; }
    int Duration { get; }
    void Issue(TextRef title, int delay, int length);
}

internal sealed class MarketTipSlip : ItemComponent, IMarketTipSlip, ILateNightProcessor, IOptionalItemStateComponent
{
    private static readonly ResourceId Dealer = new("ps","customer","shadyCustomerInformation");
    private readonly I18n.I18n texts;
    private TextRef marketEvent;
    private int days, duration;
    internal MarketTipSlip(I18n.I18n texts) => this.texts = texts;
    public TextRef EventTitle => marketEvent;
    public int DaysUntilStart => days;
    public int Duration => duration;
    public void Issue(TextRef title, int delay, int length)
    {
        if (Owner == null) throw new InvalidOperationException("The tip must belong to a document.");
        Owner.Runtime?.RequireMainThread();
        if (delay < 0) throw new ArgumentOutOfRangeException(nameof(delay));
        if (length < 1) throw new ArgumentOutOfRangeException(nameof(length));
        marketEvent = title ?? throw new ArgumentNullException(nameof(title));
        days = delay; duration = length;
        UpdateText();
    }
    public void ProcessLateNight()
    {
        if (marketEvent == null) return;
        if (--days < 0) Owner.Destroy();
        else UpdateText();
    }
    private void UpdateText()
    {
        string body = days == 0 ? texts.Bind(Dealer,"slip_today").Format(marketEvent.Value,duration) :
            texts.Bind(Dealer,"slip_days").Format(marketEvent.Value,days,duration);
        Owner.Get<ISlipText>().Body = body; Owner.CustomDescription = body;
    }
    public string StateKey => "ps::component/market_tip";
    public int SchemaVersion => 1;
    public bool HasStoredState => marketEvent != null;
    public void ResetState()
    {
        marketEvent = null;
        days = duration = 0;
    }

    public JObject SaveData() => new JObject { ["event"] = marketEvent.FullKey, ["days"] = days, ["duration"] = duration };
    public void ReadData(JObject data,int version)
    {
        if (version != 1 || data?["event"]?.Type != JTokenType.String || data["days"]?.Type != JTokenType.Integer ||
            data["duration"]?.Type != JTokenType.Integer) throw new ArgumentException("Invalid market tip.");
        Issue(texts.Bind((string)data["event"]), (int)data["days"], (int)data["duration"]);
    }
}

