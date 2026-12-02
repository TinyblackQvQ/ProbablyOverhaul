using Newtonsoft.Json.Linq;

namespace ProbablyOverhaul.Items;

/// <summary>Optional persistence contract. The component remains the sole owner of live state.</summary>
public interface IItemStateComponent : IItemComponent
{
    /// <summary>Stable component/schema identity qualified by its defining source, not the containing item's source.</summary>
    string StateKey { get; }
    int SchemaVersion { get; }

    /// <summary>Return new detached data containing persistent state, not listeners or runtime identity.</summary>
    JObject SaveData();

    /// <summary>Interpret supported saved schema versions into owned state. Restore may run on a worker before OnCreated; no Unity/global bus access.</summary>
    void ReadData(JObject data, int schemaVersion);
}

/// <summary>Omit a component's default state from snapshots. Applying such a snapshot restores the default on a live item.</summary>
public interface IOptionalItemStateComponent : IItemStateComponent
{
    bool HasStoredState { get; }
    void ResetState();
}

/// <summary>Nested/shared document persistence receives the current operation; never retain its transient state.</summary>
public interface IItemDocumentStateComponent : IItemStateComponent
{
    JObject SaveData(IItemFactory operationFactory);
    void ReadData(JObject data, int schemaVersion, IItemFactory operationFactory);
}

// Runs after all sibling components have read their state.
internal interface IItemStateReadComplete
{
    void AfterRead();
}
