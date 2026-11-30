namespace ProbablyOverhaul.I18n;

public readonly struct LanguageChange
{
    public string Locale { get; }
    public int Revision { get; }
    internal LanguageChange(string locale, int revision) { Locale = locale; Revision = revision; }
}

/// <summary>A mounted item-tree root; the root propagates the notification to its descendants.</summary>
public interface ILanguageRoot
{
    void OnLanguageChanged(LanguageChange change);
}
