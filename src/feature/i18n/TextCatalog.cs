using System;
using System.Collections.Generic;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.I18n;

/// <summary>One source's tables. Current/default references change only during writes or locale selection.</summary>
public sealed class TextCatalog : ITextLookup
{
    long ITextLookup.Revision => Revision;
    IFormatProvider ITextLookup.Culture => Owner.Culture;
    private static readonly Dictionary<string, string> Empty = new Dictionary<string, string>(StringComparer.Ordinal);
    private readonly Dictionary<string, Dictionary<string, string>> languages =
        new Dictionary<string, Dictionary<string, string>>(StringComparer.Ordinal);
    private Dictionary<string, string> current = Empty, fallback = Empty;
    internal readonly I18n Owner;
    internal long Revision { get; private set; }
    public string Source { get; }

    internal TextCatalog(I18n owner, string source) { Owner = owner; Source = source; }

    public TextRef Bind(ResourceId resource, string field) => Bind(resource, field, null);

    public TextRef Bind(ResourceId resource, string field, string fallback)
    {
        if (resource.Source != Source) throw new ArgumentException("Resource belongs to another source.", nameof(resource));
        ResourceId.ValidatePart(field, nameof(field), false);
        return new TextRef(this, resource.LocalId + ":" + field, fallback);
    }

    /// <summary>Load memory data. Complete keys are normalized here, never during a bound read.</summary>
    public void Register(string locale, IEnumerable<KeyValuePair<string, string>> texts, bool replace = false)
    {
        if (texts == null) throw new ArgumentNullException(nameof(texts));
        locale = I18n.NormalizeLocale(locale);
        var prepared = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var pair in texts)
        {
            if (string.IsNullOrEmpty(pair.Key) || pair.Value == null)
                throw new ArgumentException("Keys must be nonempty and text values cannot be null.", nameof(texts));
            string key = pair.Key;
            int separator = key.IndexOf("::", StringComparison.Ordinal);
            if (separator >= 0)
            {
                if (ResourceId.NormalizeSource(key.Substring(0, separator)) != Source)
                    throw new ArgumentException("Text key belongs to another source: " + key, nameof(texts));
                key = key.Substring(separator + 2);
            }
            prepared[key] = pair.Value;
        }
        if (replace || !languages.TryGetValue(locale, out var table)) languages[locale] = prepared;
        else foreach (var pair in prepared) table[pair.Key] = pair.Value;
        Select();
    }

    internal bool MoveEntry(string locale, string from, string to)
    {
        if (from == to || !languages.TryGetValue(locale, out var table) || !table.TryGetValue(from, out var value)) return false;
        table.TryAdd(to, value);
        table.Remove(from);
        Revision++;
        return true;
    }

    internal bool TryGetExact(string locale, string key, out string value)
    {
        value = null;
        return languages.TryGetValue(locale, out var table) && table.TryGetValue(key, out value);
    }

    public bool TryGet(string localKey, out string value) =>
        current.TryGetValue(localKey, out value) || fallback.TryGetValue(localKey, out value);

    public string Get(string localKey) => TryGet(localKey, out var value) ? value : localKey;

    public void RemoveLanguage(string locale)
    {
        languages.Remove(I18n.NormalizeLocale(locale));
        Select();
    }

    public void Clear() { languages.Clear(); Select(); }

    internal void Select()
    {
        current = languages.TryGetValue(Owner.Locale, out var selected) ? selected : Empty;
        fallback = languages.TryGetValue(Owner.DefaultLocale, out var defaults) ? defaults : Empty;
        Revision++;
    }
}
