using System;
using System.Collections.Generic;
using ProbablyOverhaul.Items;
using ProbablyOverhaul.Resources;
using NativeItem = global::GameItem;

namespace ProbablyOverhaul.Adapters.Vanilla;

/// <summary>Reads the published definitions and the current native directory on the game thread.</summary>
public static class VanillaItemCatalog
{
    /// <summary>Take a discovery snapshot on the game thread. This enumerates keys without calling any item factory.</summary>
    public static IReadOnlyList<string> GetNativeIdentifiers() => DirectoryMaster.GetIdentifierList<NativeItem>();

    /// <summary>Read the current REV13 construction delegate on the game thread, without creating a sample.
    /// The returned delegate is the registration at lookup time. Look it up again after Set or Remove.</summary>
    public static bool TryGetNativeFactory(string key, out Func<NativeItem> factory)
    {
        factory = DirectoryMaster.GetFactory<NativeItem>(key);
        return factory != null;
    }

    /// <summary>Native registration keys are opaque and need not be valid framework resource IDs.</summary>
    public static bool TryGetNative(string key, out VanillaItemReference item)
    {
        if (DirectoryMaster.Has<NativeItem>(key))
        {
            item = new VanillaItemReference(null, key);
            return true;
        }
        item = default;
        return false;
    }

    /// <summary>Look up both published entries. A native Mod may register a factory under an already translated ID.</summary>
    public static bool TryGetRegistrations(IItemRegistry framework, ResourceId id, out VanillaItemReference result)
    {
        if (framework == null) throw new ArgumentNullException(nameof(framework));
        result = default;
        if (id.Kind != "item") return false;
        framework.TryGet(id, out var definition);
        string nativeId = id.Source == ResourceId.VanillaSource && DirectoryMaster.Has<NativeItem>(id.Id) ? id.Id : null;
        if (definition == null && nativeId == null) return false;
        result = new VanillaItemReference(definition, nativeId);
        return true;
    }

    public static bool TryResolve(IItemRegistry framework, ResourceId id, out VanillaItemReference result)
    {
        if (framework == null) throw new ArgumentNullException(nameof(framework));
        result = default;
        if (id.Kind != "item") return false;
        if (framework.TryGet(id, out var definition))
        {
            result = new VanillaItemReference(definition, null);
            return true;
        }
        // Native identifiers are flat. Never resolve a different mod namespace by coincidental local name.
        return id.Source == ResourceId.VanillaSource && TryGetNative(id.Id, out result);
    }
}

/// <summary>Available framework definition and/or native identifier. The native factory is resolved at creation time.</summary>
public readonly struct VanillaItemReference
{
    public ItemDefinition FrameworkDefinition { get; }
    public string NativeId { get; }

    internal VanillaItemReference(ItemDefinition definition, string nativeId)
    {
        FrameworkDefinition = definition;
        NativeId = nativeId;
    }

    /// <summary>Create in a live native host on the game thread, with normal ownership, identity and initialization.</summary>
    public NativeItem CreateNative(bool owned = true)
    {
        if (NativeId == null) throw new InvalidOperationException("This reference has no native item.");
        if (!DirectoryMaster.Has<NativeItem>(NativeId)) throw new KeyNotFoundException(NativeId);
        return DirectoryMaster.Item(NativeId, owned);
    }
}
