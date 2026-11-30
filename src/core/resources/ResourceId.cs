using System;

namespace ProbablyOverhaul.Resources;

/// <summary>Identity of a resource definition, not a mutable item instance.</summary>
public readonly struct ResourceId : IEquatable<ResourceId>
{
    public const string VanillaSource = "probablystolen";
    public string Source { get; }
    public string Kind { get; }
    public string Id { get; }
    public string LocalId { get; }
    public string FullId { get; }

    public ResourceId(string source, string kind, string id)
    {
        Source = NormalizeSource(source);
        ValidatePart(kind, nameof(kind), false);
        ValidatePart(id, nameof(id), true);
        Kind = kind; Id = id;
        LocalId = kind + "/" + id;
        FullId = Source + "::" + LocalId;
    }

    public static string NormalizeSource(string source)
    {
        ValidatePart(source, nameof(source), false);
        source = source.ToLowerInvariant();
        return source == "ps" ? VanillaSource : source;
    }

    public static ResourceId Parse(string fullId)
    {
        if (fullId == null) throw new ArgumentNullException(nameof(fullId));
        int separator = fullId.IndexOf("::", StringComparison.Ordinal);
        int slash = separator < 0 ? -1 : fullId.IndexOf('/', separator + 2);
        if (separator <= 0 || slash <= separator + 2 || slash == fullId.Length - 1)
            throw new ArgumentException("Expected source::kind/id.", nameof(fullId));
        return new ResourceId(fullId.Substring(0, separator),
            fullId.Substring(separator + 2, slash - separator - 2), fullId.Substring(slash + 1));
    }

    internal static void ValidatePart(string value, string name, bool allowSlash)
    {
        if (string.IsNullOrWhiteSpace(value) || value.IndexOf(':') >= 0 || !allowSlash && value.IndexOf('/') >= 0)
            throw new ArgumentException("Resource parts must be nonempty and must not contain reserved separators.", name);
    }

    public bool Equals(ResourceId other) => StringComparer.Ordinal.Equals(FullId, other.FullId);
    public override bool Equals(object obj) => obj is ResourceId other && Equals(other);
    public override int GetHashCode() => FullId == null ? 0 : StringComparer.Ordinal.GetHashCode(FullId);
    public override string ToString() => FullId ?? "";
}
