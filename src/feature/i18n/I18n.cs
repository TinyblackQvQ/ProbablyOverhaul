using System;
using System.Collections.Generic;
using System.Globalization;
using ProbablyOverhaul.Resources;

namespace ProbablyOverhaul.I18n;

/// <summary>In-memory localization. Resource identity and caller-supplied literal text remain outside this service.</summary>
public sealed class I18n : IDisposable
{
    private readonly Dictionary<string, TextCatalog> sources = new Dictionary<string, TextCatalog>(StringComparer.Ordinal);
    private readonly List<RootRegistration> roots = new List<RootRegistration>();
    public string DefaultLocale { get; }
    public string Locale { get; private set; }
    public int Revision { get; private set; }
    internal CultureInfo Culture { get; private set; }
    // Offline registration diagnostics. Normal lookups do not enumerate or retain bound text.
    internal Action<TextRef> BindingObserver;

    public I18n(string defaultLocale = "en")
    {
        DefaultLocale = NormalizeLocale(defaultLocale);
        Locale = DefaultLocale;
        Culture = CultureFor(Locale);
    }

    public TextCatalog ForSource(string source)
    {
        source = ResourceId.NormalizeSource(source);
        if (!sources.TryGetValue(source, out var catalog))
            sources.Add(source, catalog = new TextCatalog(this, source));
        return catalog;
    }

    public TextRef Bind(ResourceId resource, string field) => ForSource(resource.Source).Bind(resource, field);

    /// <summary>Parse a complete key once at registration, then retain the binding.</summary>
    public TextRef Bind(string fullKey)
    {
        if (fullKey == null) throw new ArgumentNullException(nameof(fullKey));
        int field = fullKey.LastIndexOf(':');
        if (field <= fullKey.IndexOf("::", StringComparison.Ordinal) + 1 || field == fullKey.Length - 1)
            throw new ArgumentException("Expected source::kind/id:field.", nameof(fullKey));
        return Bind(ResourceId.Parse(fullKey.Substring(0, field)), fullKey.Substring(field + 1));
    }

    public bool SetLocale(string locale)
    {
        locale = NormalizeLocale(locale);
        if (Locale == locale) return false;
        Locale = locale;
        Culture = CultureFor(locale);
        foreach (var catalog in sources.Values) catalog.Select();
        Publish();
        return true;
    }

    /// <summary>Publish once after a batch of table edits. Ordinary reads never notify roots.</summary>
    public void Publish()
    {
        Revision++;
        var change = new LanguageChange(Locale, Revision);
        foreach (var registration in roots.ToArray())
            if (registration.Root != null) registration.Root.OnLanguageChanged(change);
    }

    public IDisposable MountRoot(ILanguageRoot root)
    {
        if (root == null) throw new ArgumentNullException(nameof(root));
        foreach (var registration in roots)
            if (ReferenceEquals(registration.Root, root)) throw new ArgumentException("Root is already mounted.", nameof(root));
        var mounted = new RootRegistration(this, root);
        roots.Add(mounted);
        try { root.OnLanguageChanged(new LanguageChange(Locale, Revision)); }
        catch { mounted.Dispose(); throw; }
        return mounted;
    }

    public void RemoveSource(string source)
    {
        if (sources.TryGetValue(ResourceId.NormalizeSource(source), out var catalog)) catalog.Clear();
        // Retain the empty source object so bindings observe a later re-registration too.
    }

    public void Dispose()
    {
        foreach (var registration in roots.ToArray()) registration.Dispose();
        foreach (var catalog in sources.Values) catalog.Clear();
        sources.Clear();
    }

    public static string NormalizeLocale(string locale)
    {
        if (string.IsNullOrWhiteSpace(locale)) throw new ArgumentException("Locale is required.", nameof(locale));
        locale = locale.Trim().Replace('_', '-').ToLowerInvariant();
        switch (locale)
        {
            case "en-us": return "en";
            case "zh-cn": case "zh-hans": case "zh-hans-cn": return "zh";
            default: return locale;
        }
    }

    private static CultureInfo CultureFor(string locale)
    {
        try { return CultureInfo.GetCultureInfo(locale); }
        catch (CultureNotFoundException) { return CultureInfo.InvariantCulture; }
    }

    private sealed class RootRegistration : IDisposable
    {
        private I18n owner;
        internal ILanguageRoot Root;
        internal RootRegistration(I18n owner, ILanguageRoot root) { this.owner = owner; Root = root; }
        public void Dispose()
        {
            if (owner == null) return;
            owner.roots.Remove(this);
            owner = null; Root = null;
        }
    }
}
