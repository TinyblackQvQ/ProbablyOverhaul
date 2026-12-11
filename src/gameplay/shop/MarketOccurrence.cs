using System;
using System.Collections.Generic;
using System.Linq;

namespace ProbablyOverhaul.Shop;

public readonly struct MarketOccurrence
{
    public MarketEventDefinition Definition { get; }
    public bool Announced { get; }
    public int Start { get; }
    public long End { get; }
    private readonly string[] formatArguments;
    public IReadOnlyList<string> Arguments { get; }
    public string Description(bool newspaper = false)
    {
        var text = newspaper ? Definition.NewsBody ?? Definition.Description : Definition.Description;
        return formatArguments == null ? text?.Value : text?.Format(formatArguments);
    }
    public MarketOccurrence(MarketEventDefinition definition, int start, long? end = null, bool announced = true, IReadOnlyList<string> arguments = null)
    {
        if (definition == null) throw new ArgumentNullException(nameof(definition));
        if (start < 1) throw new ArgumentOutOfRangeException(nameof(start));
        if (end < start) throw new ArgumentOutOfRangeException(nameof(end));
        Definition = definition;
        Start = start;
        Announced = announced;
        formatArguments = arguments is { Count: > 0 } ? arguments.ToArray() : null;
        Arguments = formatArguments == null ? Array.Empty<string>() : Array.AsReadOnly(formatArguments);
        End = end ?? (long)start + definition.Duration - 1;
    }
}
