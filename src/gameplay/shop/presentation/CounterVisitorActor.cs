using System;
using DG.Tweening;
using UnityEngine;

namespace ProbablyOverhaul.Unity;

public class CounterVisitorActor : MonoBehaviour
{
    private static readonly int SolidBlend = Shader.PropertyToID("_SolidBlend");
    private static readonly int MainTexture = Shader.PropertyToID("_MainTex");
    private static readonly int SolidColor = Shader.PropertyToID("_SolidColor");
    private MaterialPropertyBlock tint;
    private SpriteRenderer face;
    private Func<Transform, bool, Tween> walk;
    public bool ReverseNormalDeparture { get; set; }
    private Tween tween;
    private Vector3 entrance, counter, idleAxis;
    private float amplitude, frequency, idleTime, solidPhase;
    private Color shadow;
    private AnimationCurve fade;
    private Sprite current, requested;
    private object currentVisit, requestedVisit;
    private bool leaving, idle, unscaledIdle;
    private Vector3 poseAxis;
    private float poseAmplitude, poseFrequency;
    public SpriteRenderer FaceRenderer => face;
    public bool CanAdvance(object visit) => !leaving && currentVisit == visit && requestedVisit == visit && (current == null || idle);
    public bool AtCounter => idle && currentVisit == requestedVisit;
    public bool IdlePaused { get; set; }
    public void Tint(Color color) => face.color = color;
    internal void HideImmediately()
    {
        if (current == null && requested == null) return;
        requestedVisit = null;
        requested = null;
        Enter();
    }
    internal void ArriveAtCounter()
    {
        if (!leaving && !idle) tween?.Complete();
    }

    internal void Configure(SpriteRenderer renderer, Vector3 entrance, Func<Transform, bool, Tween> walk,
        Vector3 axis, float amplitude, float frequency, bool unscaledIdle, Color shadow, float solidPhase, AnimationCurve fade)
    {
        tint = new MaterialPropertyBlock();
        face = renderer; this.entrance = entrance; this.walk = walk;
        idleAxis = axis; this.amplitude = amplitude; this.frequency = frequency; this.unscaledIdle = unscaledIdle;
        this.shadow = shadow; this.fade = fade; this.solidPhase = solidPhase;
        face.enabled = enabled = false;
    }

    internal void Show(object visit, Sprite sprite, bool leaveByEntrance = false)
    {
        if (requestedVisit == visit && requested == sprite) return;
        requestedVisit = visit; requested = sprite;
        if (leaving) return;
        if (current == null) { Enter(); return; }
        bool reverse = leaveByEntrance || ReverseNormalDeparture;
        if (!reverse)
        {
            ArriveAtCounter();
            transform.position = counter;
        }
        leaving = true;
        idle = false;
        if (reverse)
        {
            if (tween.Elapsed() <= 0) { Enter(); return; }
            tween.OnRewind(Enter).PlayBackwards();
            return;
        }
        tween.Kill();
        tween = walk(transform,true);
        tween.OnUpdate(() => Shade(1 - tween.ElapsedPercentage())).OnComplete(Enter);
    }

    private void Enter()
    {
        tween?.Kill(); tween = null;
        leaving = idle = false;
        current = requested; currentVisit = requestedVisit;
        face.sprite = current;
        var pose = currentVisit is Shop.ShopVisit visit && visit.TryGet<Shop.ICustomerIdle>(out var profile)
            ? profile.Motion : Shop.CustomerIdleMotion.Normal;
        poseAxis = pose == Shop.CustomerIdleMotion.Shake ? Vector3.right : idleAxis;
        poseAmplitude = pose == Shop.CustomerIdleMotion.Still ? 0 : pose == Shop.CustomerIdleMotion.Shake && amplitude > 0 ? .035f : amplitude;
        poseFrequency = pose == Shop.CustomerIdleMotion.Shake ? 4 : frequency;
        face.enabled = enabled = current != null;
        if (current == null) { tween = null; return; }
        transform.position = entrance;
        Shade(0);
        tween = walk(transform, false).SetAutoKill(false);
        tween.OnUpdate(() => Shade(tween.ElapsedPercentage())).OnComplete(() =>
        {
            Shade(1); counter = transform.position; idleTime = 0; idle = true;
        });
    }

    private void Shade(float closeness)
    {
        face.color = Color.Lerp(shadow, Color.white, fade?.Evaluate(closeness) ?? closeness);
        face.GetPropertyBlock(tint);
        tint.SetTexture(MainTexture, current.texture);
        tint.SetColor(SolidColor, shadow);
        tint.SetFloat(SolidBlend, solidPhase > 0 ? Mathf.Clamp01(1 - closeness / solidPhase) : 0);
        face.SetPropertyBlock(tint);
    }

    private void Update()
    {
        if (!idle || IdlePaused || poseAmplitude == 0) return;
        idleTime += unscaledIdle ? Time.unscaledDeltaTime : Time.deltaTime;
        transform.position = counter + poseAxis * (Mathf.Sin(idleTime * poseFrequency * 2 * Mathf.PI) * poseAmplitude);
    }

    private void OnDestroy() => tween?.Kill();
}
