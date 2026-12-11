using ProbablyOverhaul.Dialogue;
using ProbablyOverhaul.Players;
using System;
using DG.Tweening;
using ProbablyOverhaul.Shop;
using UnityEngine;

namespace ProbablyOverhaul.Unity;

public class CounterArrestView : IDisposable
{
    internal static readonly Resources.ResourceId Alarm = new("ps","sound","security/alarm");
    internal static readonly Resources.ResourceId GlassDoor = new("ps","sound","security/glass");
    private readonly CounterVisitorActor lead, partner;
    private readonly Transform glass;
    private readonly Vector3 closed, open;
    private ShopVisit arrested, observed;
    private bool checkReport, arrived;
    internal bool Escaped { get; private set; }
    internal void Reported() => checkReport = true;
    private Tween motion;
    private bool glassClosed;
    private float arriveAt;
    private bool departing, dispatched, escortDeparting;
    private ShopVisit escort;
    internal bool Escorting => escort != null;
    internal bool EscortDeparture => escort != null || escortDeparting;
    internal void Escort(ShopVisit visit)
    {
        escort = visit;
        departing = true;
        escortDeparting = true;
        lead.Show(null,null);
        partner.Show(null,null);
    }
    private Sprite first, second;
    internal bool WaitingForOfficer => arrested != null && (!dispatched || first && !lead.AtCounter);
    internal bool Busy => arrested != null || departing;
    internal CounterArrestView(CounterVisitorActor lead,CounterVisitorActor partner,Transform glass,Vector3 closed)
    {
        this.lead = lead; this.partner = partner; this.glass = glass; this.closed = closed;
        open = closed + Vector3.up * 2.42f;
        glass.position = open;
    }
    private void SetGlass(bool close, Audio.AudioSystem audio)
    {
        if (glassClosed == close) return;
        glassClosed = close;
        motion?.Kill();
        motion = ShortcutExtensions.DOMove(glass,close ? closed : open,1.35f).SetEase(Ease.Linear);
        audio.Channel<Audio.EffectsChannel>().Play(GlassDoor);
    }
    internal void Update(ShopSession shop,ShopVisit current,ShopViewResources visuals,Audio.AudioSystem audio)
    {
        if (arrested != null && current != arrested)
        {
            escortDeparting = (bool?)arrested.Data["arrest.shot"] != true;
            arrested = null; departing = true; Escaped = false;
            lead.Show(null,null); partner.Show(null,null);
        }
        if (departing && lead.CanAdvance(null) && partner.CanAdvance(null))
        {
            departing = false; escortDeparting = false; SetGlass(false, audio);
            if (escort != null)
            {
                var visit = escort;
                escort = arrested = null;
                Escaped = false;
                long previous = shop.Player.Get<IPlayerWallet>().Balance;
                shop.Get<CounterSecuritySession>().FinishReportEscort(visit);
                current = shop.CurrentVisit;
                if (shop.Player.Get<IPlayerWallet>().Balance != previous) audio.Channel<Audio.EffectsChannel>().Play(ShopWindows.CashRegister);
            }
        }
        if (departing) return;
        bool inspect = checkReport || !ReferenceEquals(observed,current);
        observed = current; checkReport = false;
        if (inspect && arrested == null && current?.Data["arrest.line"] != null &&
            (int?)current.Data["arrest.outcome"] != (int)SecurityOutcome.SurvivedShot)
        {
            arrested = current; dispatched = arrived = false;
            bool shooting = (bool?)current.Data["arrest.shot"] == true;
            Escaped = (int?)current.Data["arrest.outcome"] == (int)SecurityOutcome.Aug && !shooting;
            arriveAt = Time.time + (Escaped ? 2.5f : 0);
            Sprite Portrait(string key)
            {
                var random = Gameplay.GameplayRandom.Current;
                var id = (string)current.Data[key];
                if (id == null)
                {
                    bool male = random.Next(2) == 0;
                    id = (male ? "maleSec" : "femaleSec") + random.Next(1,male ? 7 : 6);
                    current.Data[key] = id;
                }
                return visuals.Assets.GetSprite(new("ps", "sprite", "portraits/" + id));
            }
            first = visuals.Assets?.GetSprite(ShopArtwork.SecurityLeadPortrait) ?? Portrait("arrest.leadPortrait");
            second = shooting ? null : (visuals.Assets?.GetSprite(ShopArtwork.SecurityPartnerPortrait) ?? Portrait("arrest.partnerPortrait"));
            if (!shooting) SetGlass(true, audio);
            if ((string)current.Data["arrest.line"] == "alarm") audio.Channel<Audio.EffectsChannel>().Play(Alarm);
        }
        if (arrested == null || Time.time < arriveAt) return;
        if (!dispatched)
        {
            dispatched = true;
            lead.Show(arrested,first);
            if (second) partner.Show(arrested,second);
        }
        if (!arrived && (lead.AtCounter || !first))
        {
            arrived = true;
            if ((string)arrested.Data["arrest.line"] == "alarm") shop.Get<DialogueSession>().Advance();
        }
    }
    public void Dispose() { motion?.Kill(); if (glass) glass.position = open; }
}
