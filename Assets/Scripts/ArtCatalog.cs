using System;
using System.Collections.Generic;
using UnityEngine;

namespace YifuArt
{
    [Serializable] public sealed class ArtRow
    {
        public string id, resource, sourceSha256, kind, sourceLayer, sourceFile, baselineSha256;
        public float[] pivot, border;
        public bool textureOnly;
        public int width, height;
    }
    [Serializable] public sealed class ActorRow
    {
        public string id, name, staticArt;
        public string[] frames;
        public float[] seconds;
        public float displayHeight, staticVisibleHeightPx;
        public bool floating;
    }
    [Serializable] public sealed class CatalogData
    {
        public string gameName;
        public ArtRow[] assets;
        public ActorRow[] actors;
    }
    public static class ArtCatalog
    {
        private static CatalogData data;
        private static Dictionary<string, Sprite> sprites = new Dictionary<string, Sprite>();
        private static Material cachedSpriteMat;
        private static Dictionary<Texture2D, Material> spriteMatsByTexture = new Dictionary<Texture2D, Material>();
        public static CatalogData Data
        {
            get
            {
                if (data == null)
                {
                    var json = Resources.Load<TextAsset>("DaoArtCatalog");
                    if (json == null) throw new InvalidOperationException("Missing DaoArtCatalog.json");
                    data = JsonUtility.FromJson<CatalogData>(json.text);
                }
                return data;
            }
        }
        public static Sprite Sprite(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            if (sprites.TryGetValue(id, out var cached)) return cached;
            foreach (var row in Data.assets)
                if (row.id == id)
                {
                    var result = Resources.Load<Sprite>(row.resource);
                    if (result == null) throw new InvalidOperationException("Sprite not imported: " + id);
                    sprites[id] = result;
                    return result;
                }
            throw new KeyNotFoundException(id);
        }
        public static ActorRow Actor(string id)
        {
            foreach (var row in Data.actors) if (row.id == id) return row;
            throw new KeyNotFoundException(id);
        }
        public static Texture2D Texture(string id)
        {
            foreach (var row in Data.assets)
                if (row.id == id) return Resources.Load<Texture2D>(row.resource);
            return null;
        }
        public static Material SpriteMaterial()
        {
            if (cachedSpriteMat != null) return cachedSpriteMat;
            cachedSpriteMat = Resources.Load<Material>("DaoMaterials/YifuSpriteDefault");
            if (cachedSpriteMat != null) return cachedSpriteMat;
            var sh = Shader.Find("Yifu/SpriteUnlit") ?? Shader.Find("Sprites/Default");
            cachedSpriteMat = sh != null ? new Material(sh) : null;
            return cachedSpriteMat;
        }
        public static Material SpriteMaterialFor(Texture2D tex)
        {
            var baseMat = SpriteMaterial();
            if (tex == null || baseMat == null) return baseMat;
            if (spriteMatsByTexture.TryGetValue(tex, out var mat) && mat != null) return mat;
            mat = new Material(baseMat);
            mat.mainTexture = tex;
            spriteMatsByTexture[tex] = mat;
            return mat;
        }
        public static void ApplySprite(SpriteRenderer sr, Sprite sp)
        {
            if (sr == null) return;
            sr.sprite = sp;
            if (sp != null && sp.texture != null)
            {
                var mat = SpriteMaterialFor(sp.texture);
                if (mat != null) sr.sharedMaterial = mat;
            }
        }
        public static void ApplySprite(SpriteRenderer sr, string id)
        {
            if (sr == null) return;
            try { ApplySprite(sr, Sprite(id)); } catch { }
        }
        public static Material CreateGroundMaterial(Texture2D tex, Vector2 tiling)
        {
            var baseMat = Resources.Load<Material>("DaoMaterials/YifuGroundDefault");
            Material mat;
            if (baseMat != null)
            {
                mat = new Material(baseMat);
            }
            else
            {
                var sh = Shader.Find("Yifu/GroundUnlit") ?? Shader.Find("Unlit/Texture") ?? Shader.Find("UI/Default");
                mat = new Material(sh);
            }
            mat.mainTexture = tex;
            mat.mainTextureScale = tiling;
            if (mat.HasProperty("_BaseMap"))
            {
                mat.SetTexture("_BaseMap", tex);
                mat.SetTextureScale("_BaseMap", tiling);
            }
            return mat;
        }
    }
}
