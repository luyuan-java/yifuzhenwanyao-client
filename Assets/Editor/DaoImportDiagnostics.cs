using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace YifuArt.Editor
{
    public static class DaoImportDiagnostics
    {
        public static void Run()
        {
            string asset = "Assets/Resources/DaoArt/preserved-ui__bg_courtyard_landscape.png";
            string resource = "DaoArt/preserved-ui__bg_courtyard_landscape";
            var importer = (TextureImporter)AssetImporter.GetAtPath(asset);
            var report = new Report {
                version = Application.unityVersion,
                resourcePath = resource,
                assetTypes = AssetDatabase.LoadAllAssetsAtPath(asset).Select(a => a.GetType().FullName + ":" + a.name).ToArray(),
                resourceTypes = Resources.LoadAll(resource).Select(a => a.GetType().FullName + ":" + a.name).ToArray(),
                directSprite = AssetDatabase.LoadAssetAtPath<Sprite>(asset) != null,
                resourceSprite = Resources.Load<Sprite>(resource) != null,
                resourceSpriteCount = Resources.LoadAll<Sprite>(resource).Length,
                textureType = importer.textureType.ToString(), spriteMode = importer.spriteImportMode.ToString()
            };
            File.WriteAllText("IntegrationReports/sprite-diagnostics.json", JsonUtility.ToJson(report, true));
            Debug.Log(JsonUtility.ToJson(report));
        }
        [Serializable] private class Report {
            public string version, resourcePath, textureType, spriteMode;
            public string[] assetTypes, resourceTypes;
            public bool directSprite, resourceSprite;
            public int resourceSpriteCount;
        }
    }
}
