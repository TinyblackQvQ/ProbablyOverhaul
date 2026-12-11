using System.Text.Json;
using System.Text.Json.Serialization;

namespace ProbablyOverhaul.DocGen;

internal sealed class DomainCatalog
{
    public List<DomainSpec> Domains { get; }
    public IReadOnlyDictionary<string, string> FlowOverrides { get; }
    public IReadOnlyList<PathFallback> PathFallbacks { get; }
    private readonly Dictionary<string, (DomainSpec Domain, SubdomainSpec Subdomain)> byKey = new(StringComparer.Ordinal);

    private DomainCatalog(List<DomainSpec> domains, Dictionary<string, string> flowOverrides, List<PathFallback> pathFallbacks)
    {
        Domains = domains;
        FlowOverrides = flowOverrides;
        PathFallbacks = pathFallbacks;
        foreach (var domain in domains)
        {
            byKey[domain.Id] = (domain, null);
            foreach (var sub in domain.Subdomains)
                byKey[domain.Id + "/" + sub.Id] = (domain, sub);
        }
    }

    public static DomainCatalog Load(string path)
    {
        var raw = JsonSerializer.Deserialize<RawDomainMap>(File.ReadAllText(path), new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true,
            ReadCommentHandling = JsonCommentHandling.Skip
        }) ?? throw new InvalidOperationException("Failed to deserialize domain-map.json.");
        return new DomainCatalog(
            raw.Domains ?? new List<DomainSpec>(),
            raw.FlowOverrides ?? new Dictionary<string, string>(StringComparer.Ordinal),
            raw.PathFallbacks ?? new List<PathFallback>());
    }

    public string ResolveBucket(string flowShortId, string definePath, string typeSourcePath, out bool unmapped)
    {
        if (!string.IsNullOrEmpty(flowShortId) && FlowOverrides.TryGetValue(flowShortId, out var mapped) && byKey.ContainsKey(mapped))
        {
            unmapped = false;
            return mapped;
        }
        foreach (var candidate in new[] { definePath, typeSourcePath })
        {
            if (string.IsNullOrEmpty(candidate)) continue;
            string normalized = candidate.Replace('\\', '/');
            if (normalized.EndsWith("src/gameplay/registration/BuiltInFlows.cs", StringComparison.OrdinalIgnoreCase))
                continue;
            foreach (var rule in PathFallbacks)
                if (normalized.StartsWith(rule.Prefix, StringComparison.OrdinalIgnoreCase) && byKey.ContainsKey(rule.Target))
                {
                    unmapped = false;
                    return rule.Target;
                }
        }
        unmapped = true;
        return "foundation";
    }

    public string ResolveSourceDomainLabel(string relativePath)
    {
        if (string.IsNullOrEmpty(relativePath)) return "";
        string normalized = relativePath.Replace('\\', '/');
        if (normalized.StartsWith("src/", StringComparison.OrdinalIgnoreCase))
        {
            var parts = normalized.Split('/');
            if (parts.Length >= 5 && parts[1] == "gameplay" &&
                parts[2] is "agriculture" or "chemistry" or "industry" or "firearms" or "commerce" or "run" or "survival" or "world")
                return $"{parts[1]}/{parts[2]}/{parts[3]}";
            if (parts.Length >= 4) return $"{parts[1]}/{parts[2]}";
            return parts[1];
        }
        return normalized;
    }

    public bool TryGetBucket(string key, out DomainSpec domain, out SubdomainSpec subdomain)
    {
        if (byKey.TryGetValue(key, out var pair))
        {
            domain = pair.Domain;
            subdomain = pair.Subdomain;
            return true;
        }
        domain = null;
        subdomain = null;
        return false;
    }

    public static string BucketToRelPath(string bucketKey) =>
        bucketKey.Contains('/') ? bucketKey + ".md" : bucketKey + "/index.md";

    public static string BucketToLink(string bucketKey) =>
        bucketKey.Contains('/') ? "/reference/flows/" + bucketKey : "/reference/flows/" + bucketKey + "/";

    public string BucketDisplayTitle(string bucketKey)
    {
        if (!TryGetBucket(bucketKey, out var domain, out var sub)) return bucketKey;
        return sub == null ? domain.Title : $"{domain.Title} / {sub.Title}";
    }

    private sealed class RawDomainMap
    {
        [JsonPropertyName("domains")] public List<DomainSpec> Domains { get; set; }
        [JsonPropertyName("flowOverrides")] public Dictionary<string, string> FlowOverrides { get; set; }
        [JsonPropertyName("pathFallbacks")] public List<PathFallback> PathFallbacks { get; set; }
    }
}

internal sealed class DomainSpec
{
    public string Id { get; set; }
    public string Title { get; set; }
    public string Summary { get; set; }
    public string Overview { get; set; }
    public List<string> WhenToUse { get; set; } = new();
    public string GuideTitle { get; set; }
    public string GuideLink { get; set; }
    public List<SubdomainSpec> Subdomains { get; set; } = new();
}

internal sealed class SubdomainSpec
{
    public string Id { get; set; }
    public string Title { get; set; }
    public string Summary { get; set; }
    public string Overview { get; set; }
    public List<string> WhenToUse { get; set; } = new();
    public string GuideTitle { get; set; }
    public string GuideLink { get; set; }
    public List<CrossLinkSpec> CrossLinks { get; set; } = new();
}

internal sealed class CrossLinkSpec
{
    public string Text { get; set; }
    public string Link { get; set; }
}

internal sealed class PathFallback
{
    public string Prefix { get; set; }
    public string Target { get; set; }
}
