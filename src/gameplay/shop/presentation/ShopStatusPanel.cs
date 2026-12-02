using System;
using UnityEngine;

namespace ProbablyOverhaul.Unity;

internal sealed class ShopStatusPanel : MonoBehaviour
{
    private Action<string, bool> draw;
    private Action<string> log;
    private Func<float> duration;
    private float until;

    internal void Mount(Action<string, bool> draw, Func<float> duration, Action<string> log)
    {
        this.draw = draw;
        this.duration = duration;
        this.log = log;
        enabled = false;
    }

    internal void ShowMessage(string message, bool warning = false)
    {
        log?.Invoke(message);
        if (draw == null || string.IsNullOrEmpty(message)) return;
        draw(message, warning);
        until = Time.time + duration();
        enabled = true;
    }

    private void Update()
    {
        if (Time.time >= until) enabled = false;
    }

    private void OnDisable() => draw?.Invoke(null, false);
}
