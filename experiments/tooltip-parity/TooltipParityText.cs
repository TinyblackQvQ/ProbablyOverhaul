using System;
using System.Text.RegularExpressions;
using System.Linq;
using Newtonsoft.Json.Linq;

namespace ProbablyOverhaul.Integration;

internal static class TooltipParityText
{
    // Only recognized visual markup is removed. A sprite is content, even when its size/tint changes.
    private static readonly Regex Tags = new(
        @"<br\s*/?>|<sprite\b[^<>]*>|</?(?:color|b|i|u|s|size|align|font|voffset|line-height|nobr|mark|alpha)(?:=[^<>]*)?>|<#[a-f0-9]{3,8}>",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private const string AttributeValue = @"\s*=\s*(?:""([^""]*)""|'([^']*)'|([^\s/>]+))";
    private static readonly Regex SpriteId = new(@"\b(?:name|index)" + AttributeValue, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex SpriteSource = new(@"^<sprite" + AttributeValue, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static string Value(Match match) =>
        match.Groups[1].Success ? match.Groups[1].Value : match.Groups[2].Success ? match.Groups[2].Value : match.Groups[3].Value;

    internal static string Visible(string raw) => Tags.Replace(raw, tag =>
    {
        if (tag.Value.StartsWith("<br", StringComparison.OrdinalIgnoreCase)) return "\n";
        if (!tag.Value.StartsWith("<sprite", StringComparison.OrdinalIgnoreCase)) return "";
        var id = SpriteId.Match(tag.Value);
        var source = SpriteSource.Match(tag.Value);
        if (id.Success)
        {
            var atlas = source.Success ? Value(source) + "/" : "";
            var byIndex = id.Value.StartsWith("index", StringComparison.OrdinalIgnoreCase);
            return "[sprite:" + atlas + (byIndex ? "index=" : "name=") + Value(id) + "]";
        }
        return source.Success && int.TryParse(Value(source), out _) ? "[sprite:index=" + Value(source) + "]" : tag.Value;
    });

    // REV13 replaces spaces with wraps, and inserts wraps *within* wide CJK/long tokens.
    // Permit either boundary only at a newline. An ordinary missing inter-word space is still a difference.
    internal static bool Equivalent(string left, string right, out int leftOffset, out int rightOffset)
    {
        leftOffset = rightOffset = 0;
        while (true)
        {
            int leftStart = leftOffset, rightStart = rightOffset;
            bool leftBreak = SkipSpace(left, ref leftOffset), rightBreak = SkipSpace(right, ref rightOffset);
            if (leftOffset == left.Length || rightOffset == right.Length)
                return leftOffset == left.Length && rightOffset == right.Length;
            if (leftStart != 0 && rightStart != 0 && !leftBreak && !rightBreak &&
                (leftOffset != leftStart) != (rightOffset != rightStart)) return false;
            if (left[leftOffset] != right[rightOffset]) return false;
            leftOffset++;
            rightOffset++;
        }
    }

    private static bool SkipSpace(string text, ref int offset)
    {
        bool wrap = false;
        while (offset < text.Length && char.IsWhiteSpace(text[offset]))
        {
            if (text[offset] == '\n' || text[offset] == '\r') wrap = true;
            offset++;
        }
        return wrap;
    }

    internal static string Classify(JArray samples, bool native, bool po, JObject row)
    {
        var errors = new JArray();
        var variants = new JArray();
        foreach (string side in new[] { "native", "po" })
        {
            if (samples.Any(s => s[side]?["error"] != null)) errors.Add(side);
            var a = (string)samples[0][side]?["visible"];
            var b = (string)samples[1][side]?["visible"];
            if (a != null && b != null && !Equivalent(a, b, out _, out _)) variants.Add(side);
        }
        row["errorSides"] = errors;
        row["variableDefaultSides"] = variants;
        if (!native) return "missing-native";
        if (!po) return "missing-po";
        if (errors.Count != 0) return "capture-error";
        bool differs = false;
        foreach (JObject pair in samples)
        {
            bool same = Equivalent((string)pair["native"]["visible"], (string)pair["po"]["visible"], out int n, out int p);
            pair["equalText"] = same;
            if (same) continue;
            pair["firstDifference"] = new JObject { ["nativeOffset"] = n, ["poOffset"] = p };
            differs = true;
        }
        if (samples.Any(s => (bool?)s["native"]?["hasTooltip"] == false)) return "native-hover-disabled";
        if (!differs) return "same-text";
        return variants.Count > 0 ? "different-variable-default" : "different-sampled-text";
    }
}
