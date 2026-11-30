using System;
using System.Globalization;
using System.Text.RegularExpressions;

namespace ProbablyOverhaul.Adapters.Vanilla;

/// <summary>Translate the native animator's behaviour spans once when importing a dialogue table.</summary>
internal static class DialogueMarkup
{
    private static readonly Regex Behaviour = new(@"<(?<kind>wave|slide)(?:\s+a=(?<amplitude>[+-]?(?:\d+(?:\.\d+)?|\.\d+)))?>(?<text>.*?)</\k<kind>>", RegexOptions.Singleline | RegexOptions.CultureInvariant);
    internal static string Translate(string value)
    {
        if (value.IndexOf('<') < 0) return value;
        return Behaviour.Replace(value, match =>
        {
            string amplitude = match.Groups["amplitude"].Value;
            if (!float.TryParse(amplitude, NumberStyles.Float, CultureInfo.InvariantCulture, out var amount) || !float.IsFinite(amount)) amplitude = "1";
            return "<link=\"po." + match.Groups["kind"].Value + "/" + amplitude + "\">" + match.Groups["text"].Value + "</link>";
        });
    }
}
