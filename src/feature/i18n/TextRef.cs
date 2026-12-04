using System;

namespace ProbablyOverhaul.I18n;

internal interface ITextLookup
{
    string Source { get; }
    long Revision { get; }
    IFormatProvider Culture { get; }
    Func<IFormatProvider, string, object[], string> FormatterFor(string template);
    bool TryGet(string localKey, out string value);
}

/// <summary>One binding per definition/text field, retained across display calls and language changes.</summary>
public sealed class TextRef
{
    private readonly ITextLookup catalog;
    private sealed class Translation
    {
        internal readonly long Revision;
        internal readonly string Text;
        internal Translation(long revision, string text) { Revision = revision; Text = text; }
        private Func<IFormatProvider, string, object[], string> formatter;
        internal string Format(ITextLookup catalog, object[] arguments)
        {
            var format = formatter ??= catalog.FormatterFor(Text);
            return format(catalog.Culture, Text, arguments);
        }
    }
    private volatile Translation cached;
    private readonly string fallback;
    internal long Revision => catalog.Revision;
    internal IFormatProvider Culture => catalog.Culture;
    public string LocalKey { get; }
    public string FullKey { get; }
    internal TextRef(ITextLookup catalog, string localKey, string fallback = null)
    {
        this.catalog = catalog;
        this.fallback = fallback;
        LocalKey = localKey;
        FullKey = catalog.Source + "::" + localKey;
    }
    private Translation Current
    {
        get
        {
            var current = cached;
            long revision = catalog.Revision;
            if (current != null && current.Revision == revision) return current;
            var value = catalog.TryGet(LocalKey, out var text) ? text : fallback ?? FullKey;
            return cached = new Translation(revision, value);
        }
    }
    public string Value => Current.Text;
    public string Format(params object[] arguments) => Current.Format(catalog, arguments);
}
