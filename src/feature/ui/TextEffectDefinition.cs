using System;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Presentation;

namespace ProbablyOverhaul.Content;

public sealed class TextEffectDefinition : IContentDefinition
{
    public ResourceId Id { get; }
    private readonly Lazy<ITextEffect> effect;
    public ITextEffect Effect => effect.Value;
    public TextEffectDefinition(ResourceId id, Func<ITextEffect> create)
    {
        if (id.Kind != "text_effect" || string.IsNullOrEmpty(id.Id)) throw new ArgumentException("Expected a text effect ID.",nameof(id));
        Id = id;
        effect = new Lazy<ITextEffect>(create ?? throw new ArgumentNullException(nameof(create)));
    }
}
