using System;
using System.Collections.Generic;
using ProbablyOverhaul.Resources;
using ProbablyOverhaul.Presentation;

namespace ProbablyOverhaul.Content;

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
