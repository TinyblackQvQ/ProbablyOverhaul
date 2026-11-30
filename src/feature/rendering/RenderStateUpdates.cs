using System;
using System.Collections.Generic;
using ProbablyOverhaul.Runtime;

namespace ProbablyOverhaul.Unity.Visuals;

internal sealed class RenderStateRegistration : IDisposable
{
    private ItemRenderBinding owner;
    internal IRenderState State { get; }
    internal IUpdatable Frame { get; }
    internal IFixedUpdatable Fixed { get; }
    internal LinkedListNode<RenderStateRegistration> FrameNode { get; }
    internal LinkedListNode<RenderStateRegistration> FixedNode { get; }
    internal bool Active { get; set; }

    internal RenderStateRegistration(ItemRenderBinding owner, IRenderState state)
    {
        this.owner = owner;
        State = state;
        Frame = state as IUpdatable;
        Fixed = state as IFixedUpdatable;
        if (Frame != null) FrameNode = new LinkedListNode<RenderStateRegistration>(this);
        if (Fixed != null) FixedNode = new LinkedListNode<RenderStateRegistration>(this);
    }

    public void Dispose()
    {
        owner?.UnregisterState(this);
        owner = null;
    }
}

internal sealed class RenderStatePhase
{
    private readonly LinkedList<RenderStateRegistration> active = new LinkedList<RenderStateRegistration>();
    private bool ticking;
    private bool prune;

    internal void SetActive(LinkedListNode<RenderStateRegistration> node, bool value)
    {
        if (value)
        {
            if (node.List == null) active.AddLast(node);
        }
        else if (node.List != null)
        {
            if (ticking) prune = true;
            else active.Remove(node);
        }
    }

    internal void Tick(double elapsed, Action<RenderStateRegistration, double> dispatch)
    {
        if (ticking || active.Count == 0) return;
        ticking = true;
        try
        {
            var last = active.Last;
            for (var node = active.First; node != null; node = node.Next)
            {
                if (node.Value.Active) dispatch(node.Value, elapsed);
                if (ReferenceEquals(node, last)) break;
            }
        }
        finally
        {
            ticking = false;
            if (prune)
            {
                for (var node = active.First; node != null;)
                {
                    var next = node.Next;
                    if (!node.Value.Active) active.Remove(node);
                    node = next;
                }
                prune = false;
            }
        }
    }
}
