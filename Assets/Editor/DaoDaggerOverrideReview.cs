using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace YifuArt.Editor
{
    // A real PlayMode resource/import/camera check for the explicitly adopted
    // replacement. This is an art review scene, not combat gameplay validation.
    public static class DaoDaggerOverrideReview
    {
        private const string Active = "DaoDaggerReview.Active";
        private static double started, queuedAt;
        private static readonly List<string> errors = new List<string>();
        [InitializeOnLoadMethod] private static void Install()
        {
            EditorApplication.playModeStateChanged -= Changed;
            EditorApplication.playModeStateChanged += Changed;
            if (SessionState.GetBool(Active, false) && EditorApplication.isPlaying) Begin();
        }
        public static void Run()
        {
            AssetDatabase.ImportAsset("Assets/Resources/DaoArt/combat__weapon_dagger.png", ImportAssetOptions.ForceUpdate | ImportAssetOptions.ForceSynchronousImport);
            EditorSceneManager.OpenScene("Assets/Scenes/ArtIntegration.unity", OpenSceneMode.Single);
            queuedAt = EditorApplication.timeSinceStartup;
            EditorApplication.update -= EnterWhenReady;
            EditorApplication.update += EnterWhenReady;
        }
        private static void EnterWhenReady()
        {
            if (EditorApplication.isCompiling || EditorApplication.isUpdating || EditorApplication.timeSinceStartup - queuedAt < 1) return;
            EditorApplication.update -= EnterWhenReady;
            SessionState.SetBool(Active, true);
            EditorApplication.isPlaying = true;
        }
        private static void Changed(PlayModeStateChange state)
        {
            if (SessionState.GetBool(Active, false) && state == PlayModeStateChange.EnteredPlayMode) Begin();
        }
        private static void Begin()
        {
            started = EditorApplication.timeSinceStartup; errors.Clear();
            Application.logMessageReceived -= Log; Application.logMessageReceived += Log;
            EditorApplication.update -= Tick; EditorApplication.update += Tick;
        }
        private static void Log(string message, string stack, LogType type)
        {
            if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert) errors.Add(message + "\n" + stack);
        }
        private static void Tick()
        {
            if (EditorApplication.timeSinceStartup - started < 2) return;
            try
            {
                var row = ArtCatalog.Data.assets.Single(a => a.id == "combat__weapon_dagger");
                var sprite = ArtCatalog.Sprite(row.id);
                if (sprite.rect.width != 512 || sprite.rect.height != 256 || Vector2.Distance(sprite.pivot, new Vector2(104, 128)) > .01f)
                    throw new Exception("Dagger Sprite size/pivot mismatch");
                string file = "Assets/Resources/DaoArt/combat__weapon_dagger.png";
                string hash;
                using (var algorithm = SHA256.Create()) hash = BitConverter.ToString(algorithm.ComputeHash(File.ReadAllBytes(file))).Replace("-", "").ToLowerInvariant();
                if (hash != "827d2692a18187dbe324d637b9e04dcc2d40f2ed2ce51bd385c440b5d9bdb11a" || row.sourceSha256 != hash)
                    throw new Exception("Runtime resource does not use approved dagger");
                var importer = (TextureImporter)AssetImporter.GetAtPath(file);
                if (importer.textureType != TextureImporterType.Sprite || importer.textureShape != TextureImporterShape.Texture2D)
                    throw new Exception("Dagger did not import as Texture2D Sprite");
                Capture(sprite);
                Finish(null, hash);
            }
            catch (Exception error) { Finish(error.ToString(), null); }
        }
        private static void Show(Sprite sprite, Transform parent, Vector3 position, float scale, float rotation = 0)
        {
            var go = new GameObject("ApprovedDagger"); go.transform.SetParent(parent);
            go.transform.position = position; go.transform.localScale = Vector3.one * scale;
            go.transform.rotation = Quaternion.Euler(0, 0, rotation);
            go.AddComponent<SpriteRenderer>().sprite = sprite;
        }
        private static void Capture(Sprite sprite)
        {
            var root = new GameObject("ApprovedDaggerActualPlayModeReview");
            var camera = root.AddComponent<Camera>(); camera.orthographic = true;
            camera.orthographicSize = 5.625f; camera.backgroundColor = new Color(.96f, .92f, .82f);
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.transform.position = new Vector3(0, 0, -10);
            //512px-wide full sprite on left, 128px-wide game-scale read at right.
            Show(sprite, root.transform, new Vector3(-7, 2, -1), 4f / 3f);
            Show(sprite, root.transform, new Vector3(2.4f, 2, -1), 1f / 3f);
            Show(sprite, root.transform, new Vector3(-4, -2.4f, -1), 1, 90);
            var hero = Resources.Load<GameObject>("DaoActors/hero_daotong");
            var actor = UnityEngine.Object.Instantiate(hero, root.transform);
            actor.transform.position = new Vector3(4, -3.9f, 0);
            Show(sprite, root.transform, new Vector3(4, -1.6f, -1), .7f);
            var texture = new RenderTexture(1920, 1080, 24, RenderTextureFormat.ARGB32); texture.Create();
            var oldActive = RenderTexture.active; camera.targetTexture = texture; camera.Render(); RenderTexture.active = texture;
            var result = new Texture2D(1920, 1080, TextureFormat.RGB24, false);
            result.ReadPixels(new Rect(0, 0, 1920, 1080), 0, 0); result.Apply();
            Directory.CreateDirectory("IntegrationReports/captures");
            File.WriteAllBytes("IntegrationReports/captures/dagger-approved-runtime.png", result.EncodeToPNG());
            RenderTexture.active = oldActive; camera.targetTexture = null; texture.Release();
            UnityEngine.Object.DestroyImmediate(result); UnityEngine.Object.DestroyImmediate(texture); UnityEngine.Object.DestroyImmediate(root);
        }
        private static void Finish(string failure, string hash)
        {
            EditorApplication.update -= Tick; Application.logMessageReceived -= Log; SessionState.SetBool(Active, false);
            bool functional = failure == null;
            var report = new Report { timestampUtc = DateTime.UtcNow.ToString("o"), editorVersion = Application.unityVersion,
                passed = functional && errors.Count == 0, functionalChecksPassed = functional,
                editorSessionClean = errors.Count == 0, failure = failure, runtimeSha256 = hash,
                runtimeErrors = errors.Where(e => !e.Contains("UnityEditor.Search.SearchDatabase")).ToArray(),
                editorDiagnostics = errors.Where(e => e.Contains("UnityEditor.Search.SearchDatabase")).ToArray() };
            Directory.CreateDirectory("IntegrationReports");
            File.WriteAllText("IntegrationReports/dagger-override-review.json", JsonUtility.ToJson(report, true));
            EditorApplication.Exit(report.passed ? 0 : 1);
        }
        [Serializable] private class Report
        {
            public bool passed, functionalChecksPassed, editorSessionClean;
            public string timestampUtc, editorVersion, failure, runtimeSha256;
            public string[] runtimeErrors, editorDiagnostics;
            public string method = "Actual Unity Editor PlayMode Resources.Load Sprite/TextureImporter/SHA/pivot check and camera RenderTexture capture at1920x1080; art review only.";
            public string captureFile = "IntegrationReports/captures/dagger-approved-runtime.png";
            public bool realCombatGameplayVerified = false, physicalInputDevicesVerified = false;
        }
    }
}
