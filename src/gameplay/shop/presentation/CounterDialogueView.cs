using System;
using ProbablyOverhaul.Dialogue;
using UnityEngine;

namespace ProbablyOverhaul.Unity;

/// <summary>A mounted counter presentation. The visit owns dialogue progression and trade.</summary>
public interface ICounterDialogueView : IDisposable
{
    void Show(DialogueLine line, string customerName, bool visible, bool canTrade, bool showName);
    void AdvanceFromBubble();
    void Invalidate();
}

public sealed class CounterDialogueContext
{
    public RectTransform Root { get; }
    public Action Next { get; }
    public Action<int> Choose { get; }
    public Action Trade { get; }
    public Func<string,string,string> Translate { get; }
    internal CounterDialogueContext(RectTransform root, Action next, Action<int> choose, Action trade, Func<string,string,string> translate)
    { Root = root; Next = next; Choose = choose; Trade = trade; Translate = translate; }
}

public sealed partial class UnityShopScene
{
    /// <summary>Call from a registered shop scene extension after mount. The view is released on scene exit.</summary>
    public void ReplaceCounterDialogue(Func<CounterDialogueContext, ICounterDialogueView> build)
    {
        if (build == null) throw new ArgumentNullException(nameof(build));
        if (counterConversation == null) throw new InvalidOperationException("Mount the shop before replacing the counter view.");
        counterConversation.Replace(build);
    }
}
