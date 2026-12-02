using System;
using System.Collections.Generic;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Presentation;

namespace ProbablyOverhaul.Content;

public sealed class TextEffectDefinition : IContentDefinition
{
    internal static FlowOrdering DefineFlow(RegistrationPlan plan) => plan.DefineDefinitions(BuiltInFlows.TextEffects);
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

public static class StandardTextEffects
{
    public static readonly ResourceId Typewriter = new("ps","text_effect","typewriter");
    public static readonly ResourceId Swing = new("ps","text_effect","swing");
    internal static void Configure(RegistrationPlan plan) => plan.OnRegister(BuiltInFlows.TextEffects, writer =>
    {
        writer.Register(new TextEffectDefinition(Typewriter, () => TextEffect.Typewriter));
        writer.Register(new TextEffectDefinition(Swing, () => TextEffect.Swing));
    });
}
