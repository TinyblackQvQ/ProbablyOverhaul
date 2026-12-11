using System;
using System.Collections.Generic;
using System.Threading;
using System.IO;
using System.Threading.Tasks;
using ProbablyOverhaul.Audio;
using ProbablyOverhaul.Content;
using UnityEngine;

namespace ProbablyOverhaul.Resources;

public sealed class AssetWriter : ContentContext
{
    internal AssetWriter(ContentContext scope) : base(scope) { }
    private void Set(ResourceId id, string kind, string path, object value)
    {
        RequireActive();
        Assets.Set(id, kind, Source, path, value);
        Record(id, id, "Asset", true);
    }
    /// <summary>Resolve the convention relative path (<c>assets/drawable/&lt;id&gt;.png</c>) for a sprite or texture identifier.</summary>
    public static string DefaultDrawablePath(ResourceId id)
    {
        if (string.IsNullOrEmpty(id.Id)) throw new ArgumentException("A resource ID path is required.", nameof(id));
        return "assets/drawable/" + id.Id + ".png";
    }

    /// <summary>Register a sprite from its convention path <c>assets/drawable/&lt;id&gt;.png</c>.</summary>
    public void RegisterSprite(ResourceId id) => RegisterSprite(id, DefaultDrawablePath(id));
    /// <summary>Register a texture from its convention path <c>assets/drawable/&lt;id&gt;.png</c>.</summary>
    public void RegisterTexture(ResourceId id) => RegisterTexture(id, DefaultDrawablePath(id));
    public void RegisterSprite(ResourceId id, string path) => Set(id, "sprite", path, null);
    public void RegisterTexture(ResourceId id, string path) => Set(id, "texture", path, null);
    public void RegisterSprite(ResourceId id, Sprite sprite) => Set(id, "sprite", null, sprite ?? throw new ArgumentNullException(nameof(sprite)));
    public void RegisterTexture(ResourceId id, Texture2D texture) => Set(id, "texture", null, texture ?? throw new ArgumentNullException(nameof(texture)));

    /// <summary>Share the published asset resolved for <paramref name="target"/> under <paramref name="alias"/> without re-uploading.</summary>
    public void RegisterAlias(ResourceId alias, ResourceId target)
    {
        RequireActive();
        Assets.SetAlias(alias, target, Source);
        Record(alias, alias, "Alias", true);
    }

    public bool IsRegistered(ResourceId id)
    {
        RequireActive();
        return Assets.IsRegistered(id);
    }

    public bool TryGetSource(ResourceId id, out string source)
    {
        RequireActive();
        return Assets.TryGetSource(id, out source);
    }

    public bool TryGetAliasTarget(ResourceId id, out ResourceId target)
    {
        RequireActive();
        return Assets.TryGetAliasTarget(id, out target);
    }

    /// <summary>Bind a data resource to a file relative to the contributing package root.</summary>
    public void RegisterFile(ResourceId id, string path)
    {
        RequireActive();
        Assets.SetFile(id, Source, path);
        Record(id, id, "Asset", true);
    }
}
