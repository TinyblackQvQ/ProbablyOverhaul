using ProbablyOverhaul.Presentation;
using System;
using System.Collections;
using UnityEngine;
using UnityEngine.UI;

namespace ProbablyOverhaul.Unity;

internal sealed class ShopNightTransition : MonoBehaviour
{
    private Image curtain;
    private bool playing;
    internal void Play(RectTransform parent, Action advance)
    {
        if (playing) return;
        if (curtain == null)
        {
            var rect = WindowUI.Stretch(parent, "Overnight");
            var canvas = rect.gameObject.AddComponent<Canvas>();
            canvas.overrideSorting = true;
            canvas.sortingOrder = short.MaxValue;
            rect.gameObject.AddComponent<GraphicRaycaster>();
            curtain = rect.gameObject.AddComponent<Image>();
        }
        playing = true;
        curtain.gameObject.SetActive(true);
        StartCoroutine(Transition(advance));
    }
    private IEnumerator Transition(Action advance)
    {
        try
        {
            yield return Fade(0, 1);
            advance();
            yield return new WaitForSeconds(.25f);
            yield return Fade(1, 0);
        }
        finally
        {
            playing = false;
            if (curtain != null) curtain.gameObject.SetActive(false);
        }
    }
    private IEnumerator Fade(float from, float to)
    {
        var color = new Color32(41, 34, 52, 255);
        for (float time = 0; time < .2f; time += Time.deltaTime)
        {
            color.a = (byte)Mathf.RoundToInt(255 * Mathf.Lerp(from, to, time / .2f));
            curtain.color = color;
            yield return null;
        }
        color.a = (byte)(255 * to);
        curtain.color = color;
    }
}
