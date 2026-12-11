using System;
using ProbablyOverhaul.Dialogue;

namespace ProbablyOverhaul.Shop;

/// <summary>A pending player decision. Only the request currently shown by the shop can be answered.</summary>
public class ShopConfirmation
{
    public DialogueText Message { get; }
    internal Func<bool> Execute { get; }
    internal ShopConfirmation(DialogueText message, Func<bool> execute)
    { Message = message; Execute = execute; }
}

public sealed class ShopConfirmations : Components.IComponent
{
    private readonly ShopSession shop;
    internal ShopConfirmations(ShopSession shop) => this.shop = shop;

    public ShopConfirmation PendingConfirmation { get; private set; }
    public event Action ConfirmationChanged;

    public bool RequestConfirmation(DialogueText message, Func<bool> execute)
    {
        shop.RequireSessionThread();
        if (message == null) throw new ArgumentNullException(nameof(message));
        if (execute == null) throw new ArgumentNullException(nameof(execute));
        if (PendingConfirmation != null) return false;
        PendingConfirmation = new ShopConfirmation(message, execute);
        ConfirmationChanged?.Invoke();
        return true;
    }

    public bool AnswerConfirmation(ShopConfirmation request, bool accept)
    {
        shop.RequireSessionThread();
        if (request == null || !ReferenceEquals(request, PendingConfirmation)) return false;
        PendingConfirmation = null;
        ConfirmationChanged?.Invoke();
        return !accept || request.Execute();
    }
}
