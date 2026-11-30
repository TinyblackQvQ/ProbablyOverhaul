namespace ProbablyOverhaul.Resources;

/// <summary>Shared resource identity, without item or scene instance semantics.</summary>
public interface IContentDefinition
{
    ResourceId Id { get; }
}
