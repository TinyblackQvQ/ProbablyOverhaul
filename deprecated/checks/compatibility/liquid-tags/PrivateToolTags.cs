using System;
using Newtonsoft.Json.Linq;
using ProbablyOverhaul.Adapters.Vanilla;
using ProbablyOverhaul.Items;
using NativeItem = global::GameItem;

internal static class PrivateToolTags
{
    private const string Counter = "SAMPLER_COUNTER", Cleared = "SAMPLER_CHARGE", NewKey = "SAMPLE_SOURCE";
    private const string Static = "SAMPLER_MODEL", Blank = "EMPTY_READ", Modified = "SAMPLER_MODIFIED_ONLY";
    private const string StateId = "probablystolen::component/native_tool_state";
    private static TagSystem expected;

    internal static void Initialize(TagSystem tags)
    {
        tags.GetTag(Cleared).Enable().SetInt(1);
        tags.GetTag(Counter).Enable().SetInt(2);
        tags.GetTag(Static).Enable().SetString("original");
    }

    internal static void Use(NativeItem item)
    {
        var current = item.state.GetTag(Counter);
        current.SetInt(current.GetInt() + 1);
        item.state.GetTag(Cleared).Destroy();
        var data = item.state.GetTag(NewKey);
        data.identifierName = "Sample of water";
        data.SetBool(true).SetLong(9999999999L).SetDouble(-0.75).SetFloat(1.5f).SetString("2026-12-01T08:21:03.000+08:00");
        item.state.GetTag(Blank);
        item.modifiedState.GetTag(Modified).Enable();
    }

    internal static void ReadNativeSave(NativeItem item)
    {
        var node = SaveManager.EncodeNodes(item)[0];
        node.OnBeforeSerialize();
        node.OnAfterDeserialize();
        expected = node.itemState;
        if (expected.dict.ContainsKey(Cleared) || expected.dict.ContainsKey(Blank) ||
            expected.dict.ContainsKey(Modified) || !expected.dict.ContainsKey(NewKey))
            throw new Exception("unexpected native SaveItemNode filtering");
    }

    internal static void Check(IItemFactory factory, VanillaItemTargets views, IGameItem tool, IGameItem bottle, IGameItem restored)
    {
        var saved = factory.Save(tool);
        var delta = (JObject)saved["components"][StateId];
        if (delta?.Count != 3 || delta[Cleared]?.Type != JTokenType.Null ||
            delta[Counter] == null || delta[NewKey] == null) throw new Exception("private tool delta includes unrelated state");
        if (!views.TryGet(restored, out var result)) throw new Exception("restored native tool");
        foreach (string key in new[] { Counter, Cleared, NewKey, Static, Blank, Modified })
        {
            bool present = expected.dict.TryGetValue(key, out var baseline);
            if (result.state.dict.TryGetValue(key, out var tag) != present || (present &&
                (baseline.identifier != tag.identifier || baseline.identifierName != tag.identifierName ||
                baseline.valueEnabled != tag.valueEnabled || baseline.valueBool != tag.valueBool ||
                baseline.valueInt != tag.valueInt || baseline.valueFloat != tag.valueFloat || baseline.valueLong != tag.valueLong ||
                baseline.valueDouble != tag.valueDouble || baseline.valueString != tag.valueString)))
                throw new Exception("native and PO restore differ for " + key);
        }
        if (result.GetTagReadonly(NewKey).GetString() != expected.dict[NewKey].valueString)
            throw new Exception("effective restored private state");
        views.TryGet(tool, out var original);
        var retained = original.state.GetTag(Counter);
        if (views.TryEdit(tool, bottle, (a, b) => {
            a.state.dict.Remove(Counter);
            retained.SetInt(-1);
            a.state.GetTag("REJECTED").Enable();
            b.state.GetTag("IS_OWNED_TAG").ToggleEnabled();
        }) || !ReferenceEquals(retained,original.state.GetTag(Counter)) ||
            retained.GetInt() != expected.dict[Counter].valueInt || original.state.dict.ContainsKey("REJECTED"))
            throw new Exception("rejected private write or deletion not rolled back");
        try
        {
            views.TryEdit(tool,bottle,(a,_) => { a.state.GetTag(NewKey).Destroy(); throw new FormatException(); });
            throw new Exception("callback exception swallowed");
        }
        catch (FormatException) { }
        if (original.state.GetTag(NewKey).GetString() != expected.dict[NewKey].valueString ||
            !JToken.DeepEquals(delta,factory.Save(tool)["components"][StateId])) throw new Exception("aborted private delta changed");
        using var fresh = factory.Create(ToolUse.Id);
        factory.ApplyData(restored, factory.Save(fresh));
        if (result.state.dict.ContainsKey(NewKey) || result.GetTagReadonly(Cleared).GetInt() != 1 ||
            result.state.GetTag(Counter).GetInt() != 2 || factory.Save(restored)["components"][StateId] != null)
            throw new Exception("existing native tool did not revert to factory state");
    }
}
