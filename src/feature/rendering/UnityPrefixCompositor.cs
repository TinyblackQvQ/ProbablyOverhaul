using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;

namespace ProbablyOverhaul.Unity.Visuals;

/// <summary>Composites item-local layer rectangles at the item's base resolution.</summary>
public class UnityPrefixCompositor : IPrefixCompositor
{
    private readonly int itemWidth, itemHeight, maxTextureSize;
    private readonly List<Quad> quads = new List<Quad>();
    private RenderTexture target;
    private CommandBuffer commands;
    private bool disposed;

    public UnityPrefixCompositor(int width, int height)
    {
        maxTextureSize = SystemInfo.maxTextureSize;
        if (width <= 0 || width > maxTextureSize) throw new ArgumentOutOfRangeException(nameof(width));
        if (height <= 0 || height > maxTextureSize) throw new ArgumentOutOfRangeException(nameof(height));
        itemWidth = width;
        itemHeight = height;
    }

    public RenderLayerContent Compose(IReadOnlyList<RenderLayerContent> layers, Rect bounds)
    {
        if (disposed) throw new ObjectDisposedException(nameof(UnityPrefixCompositor));
        double width = Math.Ceiling((double)bounds.width * itemWidth);
        double height = Math.Ceiling((double)bounds.height * itemHeight);
        if (width > maxTextureSize || height > maxTextureSize)
            throw new ArgumentOutOfRangeException(nameof(bounds), "The prefix bounds exceed the device texture size limit.");

        bool replace = target == null || target.width < width || target.height < height;
        var previous = RenderTexture.active;
        var output = replace ? new RenderTexture((int)width, (int)height, 0, RenderTextureFormat.ARGB32)
        {
            name = "Item layer prefix",
            filterMode = FilterMode.Point,
            wrapMode = TextureWrapMode.Clamp
        } : target;
        var uv = new Rect(0, 0, (float)(width / output.width), (float)(height / output.height));
        try
        {
            if (!output.IsCreated() && !output.Create()) throw new InvalidOperationException("Could not create the item prefix texture.");
            commands ??= new CommandBuffer { name = "ProbablyOverhaul item layer prefix" };
            commands.SetRenderTarget(output);
            commands.SetViewport(new Rect(0, 0, output.width, output.height));
            commands.ClearRenderTarget(false, true, Color.clear);
            commands.SetViewProjectionMatrices(Matrix4x4.identity,
                GL.GetGPUProjectionMatrix(Matrix4x4.Ortho(0, 1, 0, 1, -1, 1), false));
            int draw = 0;
            for (int i = 0; i < layers.Count; i++)
            {
                var layer = layers[i];
                if (layer.Texture == null && layer.Material == null) continue;
                if (ReferenceEquals(layer.Texture, output))
                    throw new InvalidOperationException("A prefix input cannot sample the destination texture.");
                if (draw == quads.Count) quads.Add(new Quad());
                quads[draw++].Draw(commands, layer, bounds, uv.size);
            }
            Graphics.ExecuteCommandBuffer(commands);
        }
        catch
        {
            if (replace) UnityEngine.Object.Destroy(output);
            throw;
        }
        finally
        {
            commands?.Clear();
            RenderTexture.active = previous;
        }
        if (replace)
        {
            if (target != null) UnityEngine.Object.Destroy(target);
            target = output;
        }
        return new RenderLayerContent(output, bounds, uv: uv);
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        commands?.Release();
        foreach (var quad in quads) UnityEngine.Object.Destroy(quad.Mesh);
        quads.Clear();
        if (target != null)
        {
            target.Release();
            UnityEngine.Object.Destroy(target);
        }
    }

    private sealed class Quad
    {
        private static readonly Vector3[] vertices = { Vector3.zero, Vector3.right, new Vector3(1, 1, 0), Vector3.up };
        private static readonly int[] triangles = { 0, 2, 1, 0, 3, 2 };
        private static readonly Color32[] colors = { Color.white, Color.white, Color.white, Color.white };
        private readonly Color32[] tint = new Color32[4];
        private Color32 lastTint = Color.white;
        private static readonly int mainTexture = Shader.PropertyToID("_MainTex");
        private readonly MaterialPropertyBlock properties = new MaterialPropertyBlock();
        private readonly Vector2[] coordinates = new Vector2[4];
        private Rect previousUv;
        private int previousRot;
        private bool previousFlip;
        private bool hasUv;
        internal Mesh Mesh { get; } = new Mesh
        {
            name = "Item prefix quad",
            vertices = vertices,
            triangles = triangles,
            colors32 = colors
        };

        internal void Draw(CommandBuffer buffer, RenderLayerContent layer, Rect canvas, Vector2 validUvSize)
        {
            if (!lastTint.Equals(layer.Tint))
            {
                lastTint = layer.Tint;
                for (int i = 0; i < tint.Length; i++) tint[i] = lastTint;
                Mesh.colors32 = tint;
            }
            var uv = layer.Uv;
            int rot = layer.QuarterTurns;
            bool flip = layer.FlipX;
            if (!hasUv || !previousUv.Equals(uv) || previousRot != rot || previousFlip != flip)
            {
                float uLeft = flip ? uv.xMax : uv.xMin;
                float uRight = flip ? uv.xMin : uv.xMax;
                var bl = new Vector2(uLeft, uv.yMin);
                var br = new Vector2(uRight, uv.yMin);
                var tr = new Vector2(uRight, uv.yMax);
                var tl = new Vector2(uLeft, uv.yMax);
                switch (rot)
                {
                    case 1:
                        coordinates[0] = tl; coordinates[1] = bl; coordinates[2] = br; coordinates[3] = tr;
                        break;
                    case 2:
                        coordinates[0] = tr; coordinates[1] = tl; coordinates[2] = bl; coordinates[3] = br;
                        break;
                    case 3:
                        coordinates[0] = br; coordinates[1] = tr; coordinates[2] = tl; coordinates[3] = bl;
                        break;
                    default:
                        coordinates[0] = bl; coordinates[1] = br; coordinates[2] = tr; coordinates[3] = tl;
                        break;
                }
                Mesh.uv = coordinates;
                previousUv = uv;
                previousRot = rot;
                previousFlip = flip;
                hasUv = true;
            }
            properties.SetTexture(mainTexture, layer.Texture != null ? layer.Texture : Texture2D.whiteTexture);
            var rect = layer.Bounds ?? RenderLayerContent.ItemBounds;
            var position = new Vector3((rect.x - canvas.x) / canvas.width * validUvSize.x,
                (rect.y - canvas.y) / canvas.height * validUvSize.y, 0);
            var scale = new Vector3(rect.width / canvas.width * validUvSize.x,
                rect.height / canvas.height * validUvSize.y, 1);
            buffer.DrawMesh(Mesh, Matrix4x4.TRS(position, Quaternion.identity, scale),
                layer.Material != null ? layer.Material : Graphic.defaultGraphicMaterial, 0, 0, properties);
        }
    }
}
