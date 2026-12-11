using System;
using ProbablyOverhaul.Settings;
using UnityEngine;

namespace ProbablyOverhaul.Presentation;

internal sealed class SettingRowBinding : MonoBehaviour
{
    private Setting setting;
    private Action refresh;

    internal void Bind(Setting setting, Action refresh)
    {
        this.setting = setting;
        this.refresh = refresh;
        if (isActiveAndEnabled) OnEnable();
    }

    private void OnEnable()
    {
        if (setting == null) return;
        setting.BoxedChanged += refresh;
        refresh();
    }

    private void OnDisable()
    {
        if (setting != null) setting.BoxedChanged -= refresh;
    }
}
