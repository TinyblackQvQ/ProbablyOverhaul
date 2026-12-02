using System;
using UnityEngine;

namespace ProbablyOverhaul.Presentation;

/// <summary>The selection of one mounted Tabs control. Restoring it uses the normal tab change action.</summary>
public sealed class WindowTabSelection : MonoBehaviour
{
    public int Selected { get; internal set; }
    private int count;
    private Action<int> change;
    internal void Initialize(int initial,int count,Action<int> change)
    { Selected = initial; this.count = count; this.change = change; }
    public void Select(int index)
    {
        if ((uint)index < (uint)count && index != Selected) change(index);
    }
}
