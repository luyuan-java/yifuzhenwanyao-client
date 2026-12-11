using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.U2D;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.U2D;

namespace YifuArt.Editor
{
    /// <summary>
    /// SpriteAtlas V2 合批生成与 WebGL/全平台包体裁剪优化器（manage-sprite-atlas + optimize-web 规范）。
    /// </summary>
    public sealed class YifuBuildAndAtlasOptimizer : IPreprocessBuildWithReport
    {
        private const string AtlasDir = "Assets/Atlases";
        private const string UiAtlasPath = "Assets/Atlases/YifuUI.spriteatlasv2";
        private const string CombatAtlasPath = "Assets/Atlases/YifuCombat.spriteatlasv2";

        private static readonly HashSet<string> ExcludedSprites = new HashSet<string>(StringComparer.Ordinal)
        {
            "env_battle_ground_01",
            "env_battle_arena_center_plaza",
            "original-base__bg_courtyard_landscape",
            "original-base__bg_courtyard_portrait",
            "branding__yifu-zhen-wanyao-logo-primary",
            "branding__yifu-zhen-wanyao-brand-emblem",
            "preserved-ui__hero_demo",
        };

        public int callbackOrder => 0;

        public void OnPreprocessBuild(BuildReport report)
        {
            ApplyBuildOptimizations();
            EnsureAtlasesUpToDate(report != null ? report.summary.platform : EditorUserBuildSettings.activeBuildTarget);
        }

        [MenuItem("一符镇万妖/应用客户端包体与图集优化")]
        public static void ApplyAllFromMenu()
        {
            ApplyBuildOptimizations();
            EnsureAtlasesUpToDate(EditorUserBuildSettings.activeBuildTarget);
            AssetDatabase.SaveAssets();
            Debug.Log("[YifuOptimizer] Applied SpriteAtlas V2 packing and WebGL/graphics stripping optimizations.");
        }

        public static void ApplyBuildOptimizations()
        {
            EditorSettings.spritePackerMode = SpritePackerMode.SpriteAtlasV2;

            var webTarget = NamedBuildTarget.WebGL;
            PlayerSettings.SetIl2CppCodeGeneration(webTarget, Il2CppCodeGeneration.OptimizeSize);
            PlayerSettings.SetManagedStrippingLevel(webTarget, ManagedStrippingLevel.High);
            PlayerSettings.stripUnusedMeshComponents = true;
            PlayerSettings.WebGL.debugSymbolMode = WebGLDebugSymbolMode.Off;
            // 保留 catch 所需最小异常支持，避免 ArtCatalog.Sprite 查找 try/catch 在 WebGL 中止
            PlayerSettings.WebGL.exceptionSupport = WebGLExceptionSupport.ExplicitlyThrownExceptionsOnly;
            UnityEditor.WebGL.UserBuildSettings.codeOptimization = UnityEditor.WebGL.WasmCodeOptimization.DiskSize;

            var gsObj = new SerializedObject(GraphicsSettings.GetGraphicsSettings());
            SetIntPropIfPresent(gsObj, "m_LightmapStripping", 1);
            SetIntPropIfPresent(gsObj, "m_FogStripping", 1);
            SetIntPropIfPresent(gsObj, "m_InstancingStripping", 1);
            SetIntPropIfPresent(gsObj, "m_BrgStripping", 1);
            gsObj.ApplyModifiedPropertiesWithoutUndo();

            AssetDatabase.SaveAssets();
        }

        public static void EnsureAtlasesUpToDate(BuildTarget target)
        {
            EditorSettings.spritePackerMode = SpritePackerMode.SpriteAtlasV2;
            Directory.CreateDirectory(AtlasDir);

            string[] guids = AssetDatabase.FindAssets("t:Sprite", new[] { "Assets/Resources/DaoArt" });
            var uiSprites = new List<UnityEngine.Object>();
            var combatSprites = new List<UnityEngine.Object>();

            for (int i = 0; i < guids.Length; i++)
            {
                string path = AssetDatabase.GUIDToAssetPath(guids[i]);
                if (string.IsNullOrEmpty(path) || !path.StartsWith("Assets/") || path.Contains("/Packages/")) continue;
                string stem = Path.GetFileNameWithoutExtension(path);
                if (ExcludedSprites.Contains(stem)) continue;

                var sp = AssetDatabase.LoadAssetAtPath<Sprite>(path);
                if (sp == null) continue;
                // 仅按单图自身 rect（而非已被合图后的图集 texture 尺寸）筛选 <=512px 的高频 UI/图标/弹幕/粒子/道具打入 2048 图集；1024px 角色大帧保留直采，避免裂出数十张单图浪费页
                if (sp.rect.width > 512f || sp.rect.height > 512f) continue;
                if (stem.StartsWith("preserved-ui__", StringComparison.Ordinal))
                    uiSprites.Add(sp);
                else
                    combatSprites.Add(sp);
            }

            WriteAtlas(UiAtlasPath, uiSprites.ToArray(), padding: 2, alphaDilation: false);
            WriteAtlas(CombatAtlasPath, combatSprites.ToArray(), padding: 4, alphaDilation: true);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);

            var a1 = AssetDatabase.LoadAssetAtPath<SpriteAtlas>(UiAtlasPath);
            var a2 = AssetDatabase.LoadAssetAtPath<SpriteAtlas>(CombatAtlasPath);
            var packList = new List<SpriteAtlas>();
            if (a1 != null) packList.Add(a1);
            if (a2 != null) packList.Add(a2);
            if (packList.Count > 0)
            {
                SpriteAtlasUtility.PackAtlases(packList.ToArray(), target);
            }
            Debug.Log($"[SpriteAtlasV2] Packed YifuUI({uiSprites.Count}) & YifuCombat({combatSprites.Count}) for {target}.");
        }

        private static void WriteAtlas(string atlasPath, UnityEngine.Object[] packables, int padding, bool alphaDilation)
        {
            if (packables == null || packables.Length == 0) return;

            var atlasAsset = new SpriteAtlasAsset();
            atlasAsset.Add(packables);
            SpriteAtlasAsset.Save(atlasAsset, atlasPath);
            AssetDatabase.ImportAsset(atlasPath);

            var importer = AssetImporter.GetAtPath(atlasPath) as SpriteAtlasImporter;
            if (importer == null) return;

            var tex = importer.textureSettings;
            tex.filterMode = FilterMode.Bilinear;
            tex.generateMipMaps = false;
            tex.sRGB = true;
            importer.textureSettings = tex;

            var pack = importer.packingSettings;
            pack.padding = padding;
            pack.enableTightPacking = false; // 保留 9 宫格边界与序列帧对齐
            pack.enableRotation = false;
            pack.enableAlphaDilation = alphaDilation;
            importer.packingSettings = pack;

            importer.includeInBuild = true;
            SetPlatformSettings(importer, "Android", TextureImporterFormat.ASTC_6x6, 2048);
            SetPlatformSettings(importer, "iOS", TextureImporterFormat.ASTC_6x6, 2048);
            SetPlatformSettings(importer, "WebGL", TextureImporterFormat.ASTC_6x6, 2048);
            importer.SaveAndReimport();
        }

        private static void SetPlatformSettings(SpriteAtlasImporter importer, string platformName, TextureImporterFormat format, int maxSize)
        {
            importer.SetPlatformSettings(new TextureImporterPlatformSettings
            {
                name = platformName,
                overridden = true,
                maxTextureSize = maxSize,
                format = format,
                compressionQuality = 60,
            });
        }

        private static void SetIntPropIfPresent(SerializedObject so, string propName, int value)
        {
            var prop = so.FindProperty(propName);
            if (prop != null) prop.intValue = value;
        }
    }
}
