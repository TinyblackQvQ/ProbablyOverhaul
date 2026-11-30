using ProbablyOverhaul.Items;
using ProbablyOverhaul.I18n;

namespace ProbablyOverhaul.Gameplay;

public sealed class ItemFlavorText : ISharableComponent
{
    private readonly TextRef text;
    public string Text => text.Value;
    public ItemFlavorText(TextRef text) => this.text = text ?? throw new System.ArgumentNullException(nameof(text));
}
