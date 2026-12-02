using ProbablyOverhaul.Items;
using ProbablyOverhaul.I18n;

namespace ProbablyOverhaul.Gameplay;

public interface IItemFlavorText : IItemComponent
{
    string Text { get; }
}

public sealed class ItemFlavorText : ISharableComponent, IItemFlavorText
{
    private readonly TextRef text;
    public string Text => text.Value;
    public ItemFlavorText(TextRef text) => this.text = text ?? throw new System.ArgumentNullException(nameof(text));
}
