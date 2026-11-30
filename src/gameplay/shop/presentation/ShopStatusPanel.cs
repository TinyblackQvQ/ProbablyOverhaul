using System;
using TMPro;
using UnityEngine;

namespace ProbablyOverhaul.Unity;

internal sealed class ShopStatusPanel : MonoBehaviour
{
    private TMP_Text label;
    private Action<string> log;
    private float expiry;
    internal void Mount(TMP_Text status, Action<string> record)
    {
        label = status;
        log = record;
        label.raycastTarget = false;
        enabled = false;
    }
    internal void ShowMessage(string message)
    {
        log?.Invoke(message);
        label.text = message;
        expiry = Time.unscaledTime + 3;
        enabled = true;
    }
    private void Update()
    {
        if (Time.unscaledTime < expiry) return;
        label.text = "";
        enabled = false;
    }
    internal void Invalidate(TMP_FontAsset font) => label.font = font;
}
