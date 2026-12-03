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
    public void RegisterSprite(ResourceId id, string path) => Set(id, "sprite", path, null);
    public void RegisterTexture(ResourceId id, string path) => Set(id, "texture", path, null);
    public void RegisterSprite(ResourceId id, Sprite sprite) => Set(id, "sprite", null, sprite ?? throw new ArgumentNullException(nameof(sprite)));
    public void RegisterTexture(ResourceId id, Texture2D texture) => Set(id, "texture", null, texture ?? throw new ArgumentNullException(nameof(texture)));

    /// <summary>Bind a data resource to a file relative to the contributing package root.</summary>
    public void RegisterFile(ResourceId id, string path)
    {
        RequireActive();
        Assets.SetFile(id, Source, path);
        Record(id, id, "Asset", true);
    }
}
