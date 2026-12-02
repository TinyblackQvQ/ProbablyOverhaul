using System;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.I18n;
using ProbablyOverhaul.Items;

namespace ProbablyOverhaul.Machines;

/// <summary>Additional effect lines for the module readout. Mutable providers notify the item when the text changes.</summary>
public interface IModuleEffectDescription : IItemComponent
{
    string Description { get; }
}

public static class ModuleDescriptions
{
    private sealed class Effect : IModuleEffectDescription, ISharableComponent
    {
        private readonly TextRef text;
        private readonly object[] arguments;
        internal Effect(TextRef text, object[] arguments)
        { this.text = text; this.arguments = arguments; }
        public string Description => arguments.Length == 0 ? text.Value : text.Format(arguments);
    }

    /// <summary>Bind the definition's localized module_effect field at registration.</summary>
    public static ItemDefinition WithModuleEffect(this ItemDefinition definition, ItemWriter writer, params object[] arguments)
    {
        var text = writer.Texts.Bind(definition.Id, "module_effect");
        var effect = new Effect(text, arguments.Length == 0 ? Array.Empty<object>() : (object[])arguments.Clone());
        definition.Extend(builder => builder.Add<IModuleEffectDescription>(effect));
        return definition;
    }
}
