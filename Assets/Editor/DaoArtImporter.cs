using System.IO;
using UnityEditor;
using UnityEngine;

namespace YifuArt.Editor
{
    /// <summary>
    /// 跨平台贴图导入器：
    /// - 保留 PC/桌面端高质量无损显示与精确 9 宫格 / Pivot；
    /// - 为 Android / iOS / WebGL 小游戏自动配置 ASTC 6x6 平台压缩覆盖，严控首包与显存。
    /// </summary>
    public sealed class DaoArtImporter : AssetPostprocessor
    {
        private void OnPreprocessTexture()
        {
            if (!assetPath.StartsWith("Assets/Resources/DaoArt/")) return;
            var catalog = JsonUtility.FromJson<CatalogData>(File.ReadAllText("Assets/Resources/DaoArtCatalog.json"));
            string id = Path.GetFileNameWithoutExtension(assetPath);
            foreach (var row in catalog.assets)
            {
                if (row.id != id) continue;
                var importer = (TextureImporter)assetImporter;
                importer.textureType = row.textureOnly ? TextureImporterType.Default : TextureImporterType.Sprite;
                importer.textureShape = TextureImporterShape.Texture2D;
                importer.spriteImportMode = SpriteImportMode.Single;
                importer.spritePixelsPerUnit = 128;
                importer.mipmapEnabled = false;
                importer.isReadable = false;
                importer.alphaIsTransparency = !row.textureOnly;
                importer.sRGBTexture = row.id != "env_repeat_noise";
                importer.npotScale = TextureImporterNPOTScale.None;
                importer.filterMode = FilterMode.Bilinear;
                importer.wrapMode = row.textureOnly ? TextureWrapMode.Repeat : TextureWrapMode.Clamp;
                importer.textureCompression = TextureImporterCompression.Uncompressed;
                importer.maxTextureSize = 2048;

                ApplyPlatformCompression(importer, "Android", TextureImporterFormat.ASTC_6x6, 1024);
                ApplyPlatformCompression(importer, "iPhone", TextureImporterFormat.ASTC_6x6, 1024);
                ApplyPlatformCompression(importer, "WebGL", TextureImporterFormat.ASTC_6x6, 1024);

                if (!row.textureOnly)
                {
                    var settings = new TextureImporterSettings();
                    importer.ReadTextureSettings(settings);
                    settings.textureShape = TextureImporterShape.Texture2D;
                    settings.spriteAlignment = (int)SpriteAlignment.Custom;
                    settings.spritePivot = new Vector2(row.pivot[0], row.pivot[1]);
                    settings.spriteBorder = new Vector4(row.border[0], row.border[1], row.border[2], row.border[3]);
                    settings.spriteMeshType = SpriteMeshType.FullRect;
                    importer.SetTextureSettings(settings);
                }
                break;
            }
        }

        private static void ApplyPlatformCompression(TextureImporter importer, string platformName, TextureImporterFormat format, int maxSize)
        {
            var ps = importer.GetPlatformTextureSettings(platformName);
            ps.overridden = true;
            ps.format = format;
            ps.maxTextureSize = maxSize;
            ps.compressionQuality = 60;
            importer.SetPlatformTextureSettings(ps);
        }
    }
}
