using ProbablyOverhaul.Content;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;

namespace Orchard;

[ContentEntry(typeof(ItemEntries), "missing_constructor")]
internal sealed class MissingConstructor : ItemDefinition
{
    internal MissingConstructor(ResourceId id, int count) : base(id) { }
}

internal static class InvalidEntries
{
    [ContentEntry(typeof(string), "no_adapter")]
    internal static ItemDefinition WrongAdapter(ResourceId id) => new(id, _ => { });

    [ContentEntry(typeof(ItemEntries), "wrong_result")]
    internal static int WrongResult() => 1;

    [ContentEntry(typeof(ItemEntries), "other::item/id")]
    internal static ItemDefinition QualifiedId(ResourceId id) => new(id, _ => { });

    [ContentEntry(typeof(ItemEntries), "wrench")]
    internal static ItemDefinition Duplicate(ResourceId id) => new(id, _ => { });
}
