using System;
using System.Collections.Generic;
using UnityEngine;

namespace ProbablyOverhaul.Unity;

/// <summary>Runs the close-up using the installed scene's frames. All time belongs to the presentation.</summary>
internal sealed class CounterShotView
{
    private readonly Transform hand;
    private readonly Vector3 rest;
    private readonly GameObject flash, prompts, body;
    private readonly Action playFlash;
    private readonly SpriteRenderer wound, fall;
    private readonly IReadOnlyList<Sprite> wounds, falls;
    private readonly float woundTime, fallTime;
    private readonly Color darken;
    private float firedAt;
    private bool survives;
    private int woundFrame, fallFrame;
    internal bool Playing { get; private set; }

    internal CounterShotView(Transform hand,GameObject flash,Action playFlash,GameObject prompts,
        SpriteRenderer wound,IReadOnlyList<Sprite> wounds,float woundTime,SpriteRenderer fall,
        IReadOnlyList<Sprite> falls,float fallTime,GameObject body,Color darken)
    {
        this.hand = hand; rest = hand.localPosition;
        this.flash = flash; this.playFlash = playFlash; this.prompts = prompts;
        this.wound = wound; this.wounds = wounds; this.woundTime = woundTime;
        this.fall = fall; this.falls = falls; this.fallTime = fallTime;
        this.body = body; this.darken = darken;
    }

    internal void Reset()
    {
        Playing = false;
        flash.SetActive(false);
        hand.localPosition = rest;
        wound.gameObject.SetActive(false);
        fall.gameObject.SetActive(false);
    }

    internal void ShowBody(bool visible)
    {
        if (body.activeSelf != visible) body.SetActive(visible);
    }

    internal void Fire(bool survivor)
    {
        survives = survivor;
        firedAt = Time.time;
        Playing = true;
        woundFrame = fallFrame = -1;
        prompts.SetActive(false);
        playFlash();
    }

    // REV13 Arm animates in world units, independently of pointer position or the simulation tick.
    internal void Update(CounterVisitorActor actor,Action collapse)
    {
        float time = Time.time;
        float age = time - firedAt;
        float breath = time * .25f * 2 * Mathf.PI;
        float beat = Mathf.Repeat(time * 1.1f,1f);
        float Pulse(float center,float width)
        {
            float offset = Mathf.Repeat(beat-center+.5f,1f)-.5f;
            return Mathf.Exp(-offset*offset/(2*width*width));
        }
        float impulse = Playing ? (age < .05f ? age/.05f : Mathf.Clamp01(1-(age-.05f)/.25f)) : 0;
        hand.localPosition = rest + new Vector3(Mathf.Sin(breath*.7f)*.02f+impulse*.25f,
            Mathf.Sin(breath)*.04f+(Pulse(0,.08f)+.5f*Pulse(.15f,.048f))*.005f+impulse*.25f,0);
        if (!Playing) return;
        int count = survives ? Math.Min(3,wounds.Count) : wounds.Count;
        int frame = (int)(age/woundTime);
        int visibleFrame = survives && count > 0 ? Math.Min(count-1,frame) : frame;
        if (visibleFrame != woundFrame)
        {
            woundFrame = visibleFrame;
            wound.gameObject.SetActive(visibleFrame < count);
            if (visibleFrame < count) wound.sprite = wounds[visibleFrame];
            if (!survives && frame >= 1) actor?.Tint(darken);
        }
        if (survives)
        {
            if (age >= Math.Max(0,count-1)*woundTime+.6f) Reset();
            return;
        }
        float elapsed = age - Math.Min(2,count)*woundTime;
        if (elapsed < 0) return;
        if (fallFrame < 0) actor?.HideImmediately();
        int index = (int)(elapsed/fallTime);
        if (fallFrame == index) return;
        int soundFrame = Math.Max(0,falls.Count-2);
        if (falls.Count > 0 && fallFrame < soundFrame && index >= soundFrame) collapse();
        fallFrame = index;
        if (index < falls.Count)
        {
            fall.sprite = falls[index];
            fall.gameObject.SetActive(true);
        }
        else
        {
            Reset();
            ShowBody(true);
        }
    }
}
