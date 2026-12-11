using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace ProbablyOverhaul.Unity;

// Tint the enclosed transparent parts of an outline icon without coloring the surrounding atlas.
internal sealed class SummaryIconBackdrop : MonoBehaviour
{
    private Sprite disc;
    private Texture2D texture;

    internal static void Draw(RectTransform parent, Sprite artwork, Color tint)
    {
        var rect = RunSummaryWidgets.Rect(parent,"disc");
        RunSummaryWidgets.Stretch(rect);
        var owner = rect.gameObject.AddComponent<SummaryIconBackdrop>();
        var image = rect.gameObject.AddComponent<Image>();
        image.raycastTarget = false;
        image.color = tint;
        if (artwork.packed && artwork.packingMode == SpritePackingMode.Tight) return;
        var region = artwork.textureRect;
        float scale = Mathf.Min(1,256f / Mathf.Max(region.width,region.height));
        int width = Mathf.Max(1,Mathf.RoundToInt(region.width * scale));
        int height = Mathf.Max(1,Mathf.RoundToInt(region.height * scale));
        var source = artwork.texture;
        var target = RenderTexture.GetTemporary(width,height,0,RenderTextureFormat.ARGB32);
        var old = RenderTexture.active;
        try
        {
            Graphics.Blit(source,target,new Vector2(region.width / source.width,region.height / source.height),
                new Vector2(region.x / source.width,region.y / source.height));
            RenderTexture.active = target;
            owner.texture = new Texture2D(width,height,TextureFormat.RGBA32,false) { filterMode = FilterMode.Point };
            owner.texture.ReadPixels(new Rect(0,0,width,height),0,0);
        }
        finally { RenderTexture.active = old; RenderTexture.ReleaseTemporary(target); }
        var mask = owner.texture.GetPixels32();
        var connected = new bool[mask.Length];
        var pending = new Queue<int>();
        void Visit(int index)
        {
            if (!connected[index] && mask[index].a < 128) { connected[index] = true; pending.Enqueue(index); }
        }
        for (int x = 0; x < width; x++) { Visit(x); Visit(mask.Length - 1 - x); }
        for (int y = 0; y < height; y++) { Visit(y*width); Visit((y+1)*width-1); }
        while (pending.Count != 0)
        {
            int i = pending.Dequeue();
            if (i % width > 0) Visit(i-1);
            if (i % width < width-1) Visit(i+1);
            if (i >= width) Visit(i-width);
            if (i < mask.Length-width) Visit(i+width);
        }
        bool hasFill = false;
        for (int i = 0; i < mask.Length; i++)
        {
            bool fill = !connected[i] && mask[i].a < 128;
            mask[i] = fill ? new Color32(255,255,255,255) : default;
            hasFill |= fill;
        }
        if (!hasFill) return;
        owner.texture.SetPixels32(mask);
        owner.texture.Apply(false,true);
        owner.disc = Sprite.Create(owner.texture,new Rect(0,0,width,height),new Vector2(.5f,.5f));
        image.sprite = owner.disc;
    }

    private void OnDestroy()
    {
        if (disc) Destroy(disc);
        if (texture) Destroy(texture);
    }
}
