using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

namespace YifuArt.Editor
{
    // Real Editor/PlayMode art review. No combat, game-business flow or device
    // acceptance is inferred from resource checks or camera-rendered review pages.
    public static class DaoReferenceRefreshReview
    {
        private const string Active = "DaoReferenceRefreshReview.Active";
        private static double queuedAt, since, started;
        private static int stage;
        private static GameObject root;
        private static Camera camera;
        private static Canvas canvas;
        private static Font font;
        private static Image explosionImage, fireImage;
        private static Material groundMaterial;
        private static readonly List<string> checks = new List<string>();
        private static readonly List<string> errors = new List<string>();
        private static readonly List<string> captures = new List<string>();
        private static readonly List<AssetCheck> assets = new List<AssetCheck>();
        private static readonly Dictionary<string, HashSet<Sprite>> poses = new Dictionary<string, HashSet<Sprite>>();
        private static readonly HashSet<Sprite> explosionPoses = new HashSet<Sprite>();
        private static readonly HashSet<Sprite> firePoses = new HashSet<Sprite>();
        private static string manifestHash;
        private static int groundEdgeDifference;

        [InitializeOnLoadMethod] private static void Install()
        {
            EditorApplication.playModeStateChanged -= Changed;
            EditorApplication.playModeStateChanged += Changed;
            if (SessionState.GetBool(Active, false) && EditorApplication.isPlaying) Begin();
        }

        public static void Run()
        {
            try
            {
                var catalog = JsonUtility.FromJson<CatalogData>(File.ReadAllText("Assets/Resources/DaoArtCatalog.json"));
                if (catalog.assets.Count(a => a.sourceLayer == "v3") != 115)
                    throw new Exception("Prepare the approved115-entryv3manifest before starting this review.");
                AssetDatabase.ImportAsset("Assets/Resources/DaoArtCatalog.json", ImportAssetOptions.ForceUpdate | ImportAssetOptions.ForceSynchronousImport);
                foreach (var row in catalog.assets.Where(a => a.sourceLayer == "v3"))
                    AssetDatabase.ImportAsset("Assets/Resources/" + row.resource + ".png", ImportAssetOptions.ForceUpdate | ImportAssetOptions.ForceSynchronousImport);
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                queuedAt = EditorApplication.timeSinceStartup;
                // Pass through the Editor's initial delayed callbacks before the
                // minimum idle wait; this is not a Search-specific ready signal.
                EditorApplication.delayCall += QueuePlay;
            }
            catch (Exception error) { Finish(error.ToString()); }
        }
        private static void QueuePlay()
        {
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
            stage = 0; started = since = EditorApplication.timeSinceStartup;
            checks.Clear(); errors.Clear(); captures.Clear(); assets.Clear(); poses.Clear();
            explosionPoses.Clear(); firePoses.Clear();
            Application.logMessageReceived -= Log; Application.logMessageReceived += Log;
            EditorApplication.update -= Tick; EditorApplication.update += Tick;
        }
        private static void Log(string message, string stack, LogType type)
        {
            if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert) errors.Add(message + "\n" + stack);
        }
        private static string Hash(string file)
        {
            using (var algorithm = SHA256.Create())
                return BitConverter.ToString(algorithm.ComputeHash(File.ReadAllBytes(file))).Replace("-", "").ToLowerInvariant();
        }
        private static void Require(bool value, string description)
        {
            if (!value) throw new Exception(description);
            checks.Add(description);
        }
        private static void ValidateResources()
        {
            string file = Path.GetFullPath("../full-game-art-v1/runtime-overrides-v3/manifest.json");
            var manifest = JsonUtility.FromJson<OverrideManifest>(File.ReadAllText(file)); manifestHash = Hash(file);
            Require(manifest.schemaVersion == 1 && manifest.assets.Length == 115 && manifest.assets.Select(a => a.id).Distinct().Count() == 115, "Approvedv3manifest contains115unique resource IDs");
            Require(ArtCatalog.Data.assets.Length == 242 && ArtCatalog.Data.assets.Count(a => a.sourceLayer == "v3") == 115, "Live catalog selects115v3resources out of242");
            foreach (var entry in manifest.assets)
            {
                var row = ArtCatalog.Data.assets.Single(a => a.id == entry.id);
                string path = "Assets/Resources/" + row.resource + ".png";
                string copiedHash = Hash(path);
                if (!entry.userAdoptionApproved || row.sourceLayer != "v3" || copiedHash != entry.sha256 || copiedHash != row.sourceSha256)
                    throw new Exception("v3runtime SHA/adoption mismatch " + row.id);
                var importer = (TextureImporter)AssetImporter.GetAtPath(path);
                if (importer == null || importer.textureShape != TextureImporterShape.Texture2D)
                    throw new Exception("Missing Texture2D importer " + row.id);
                var texture = Resources.Load<Texture2D>(row.resource);
                if (texture == null || texture.width != entry.size[0] || texture.height != entry.size[1])
                    throw new Exception("Runtime texture dimensions mismatch " + row.id);
                Sprite sprite = null;
                if (!row.textureOnly)
                {
                    sprite = ArtCatalog.Sprite(row.id);
                    var expectedPivot = new Vector2(entry.pivot[0] * entry.size[0], entry.pivot[1] * entry.size[1]);
                    var expectedBorder = new Vector4(entry.borderLeftBottomRightTop[0], entry.borderLeftBottomRightTop[1], entry.borderLeftBottomRightTop[2], entry.borderLeftBottomRightTop[3]);
                    if (importer.textureType != TextureImporterType.Sprite || sprite.rect.size != new Vector2(entry.size[0], entry.size[1]) || Vector2.Distance(sprite.pivot, expectedPivot) > .01f || Vector4.Distance(sprite.border, expectedBorder) > .01f)
                        throw new Exception("Actual Sprite size/pivot/border mismatch " + row.id);
                }
                else if (importer.textureType != TextureImporterType.Default || importer.wrapMode != TextureWrapMode.Repeat || texture.wrapMode != TextureWrapMode.Repeat)
                    throw new Exception("Actual Repeat texture contract mismatch " + row.id);
                assets.Add(new AssetCheck { id = row.id, sha256 = copiedHash, sourceLayer = row.sourceLayer,
                    textureType = importer.textureType.ToString(), width = texture.width, height = texture.height, passed = true });
            }
            Require(assets.Count == 115, "All115actual textures/Sprites match approved SHA,size,pivot,border");
            Require(CharacterStatics().Length == 27, "Twenty-seven approved character static/portrait/target images resolve");
            Require(ArtCatalog.Data.actors.Length == 11 && ArtCatalog.Data.actors.All(a => a.frames.Length == 4 && a.frames.All(f => ArtCatalog.Sprite(f) != null)), "Eleven actors resolve all44adopted walk sprites");
            foreach (string id in NineSliceIds)
            {
                var sprite = ArtCatalog.Sprite(id);
                if (sprite.border.sqrMagnitude <= 0) throw new Exception("Nine-slice border missing " + id);
            }
            Require(true, "Five approved panels/buttons have actual imported nine-slice borders");
            ValidateGroundPixels();
        }
        private static readonly string[] NineSliceIds = { "original-base__panel_main", "original-base__panel_surface", "original-base__panel_small", "original-base__button_primary", "original-base__button_secondary" };
        private static ArtRow[] CharacterStatics()
        {
            var identities = new HashSet<string>(ArtCatalog.Data.actors.Select(a => a.staticArt));
            return ArtCatalog.Data.assets.Where(a => a.sourceLayer == "v3" && (identities.Contains(a.id) || a.id.EndsWith("_portrait", StringComparison.Ordinal) || a.id.EndsWith("_target", StringComparison.Ordinal))).ToArray();
        }
        private static void ValidateGroundPixels()
        {
            var image = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            if (!image.LoadImage(File.ReadAllBytes("Assets/Resources/DaoArt/env_battle_ground_01.png"))) throw new Exception("Unity PNG ground decode failed");
            var pixels = image.GetPixels32(); int width = image.width, height = image.height;
            groundEdgeDifference = 0;
            for (int y = 0; y < height; y++) groundEdgeDifference = Mathf.Max(groundEdgeDifference, Difference(pixels[y * width], pixels[y * width + width - 1]));
            for (int x = 0; x < width; x++) groundEdgeDifference = Mathf.Max(groundEdgeDifference, Difference(pixels[x], pixels[(height - 1) * width + x]));
            UnityEngine.Object.DestroyImmediate(image);
            Require(groundEdgeDifference == 0, "Unity PNG decode confirms opposite ground edges match exactly");
        }
        private static int Difference(Color32 a, Color32 b) { return Mathf.Max(Mathf.Abs(a.r - b.r), Mathf.Abs(a.g - b.g), Mathf.Abs(a.b - b.b)); }
        private static void Next() { stage++; since = EditorApplication.timeSinceStartup; }
        private static void Tick()
        {
            try
            {
                double age = EditorApplication.timeSinceStartup - since;
                if (EditorApplication.timeSinceStartup - started > 120) throw new TimeoutException("v3review timed out at stage " + stage);
                AnimateFX(); SampleActors();
                if (stage == 0 && age > .5) { ValidateResources(); BuildStaticPage(1920, 1080); Next(); }
                else if (stage == 1 && age > .4) { Capture("v3-character-statics-landscape", 1920, 1080); BuildStaticPage(1080, 1920); Next(); }
                else if (stage == 2 && age > .4) { Capture("v3-character-statics-portrait", 1080, 1920); BuildControls(1920, 1080); Next(); }
                else if (stage == 3 && age > 1.4)
                {
                    Require(explosionPoses.Count == 6 && firePoses.Count == 6, "Both six-frame FX previews actually show all sixdistinctSprites in PlayMode");
                    Capture("v3-controls-fx-landscape", 1920, 1080); BuildControls(1080, 1920); Next();
                }
                else if (stage == 4 && age > .8) { Capture("v3-controls-fx-portrait", 1080, 1920); BuildWalkPage(1920, 1080); Next(); }
                else if (stage == 5 && age > 1.4)
                {
                    Require(poses.Count == 11 && poses.Values.All(p => p.Count == 4), "All11liveAnimator loops rendered fourdistinctSprites after v3static integration");
                    Capture("v3-walk-ground-landscape", 1920, 1080); BuildWalkPage(1080, 1920); Next();
                }
                else if (stage == 6 && age > 1.4)
                {
                    Capture("v3-walk-ground-portrait", 1080, 1920);
                    Require(captures.Count == 6, "SixactualLandscape/PortraitCamera captures written");
                    Finish(null);
                }
            }
            catch (Exception error) { Finish(error.ToString()); }
        }
        private static void AnimateFX()
        {
            int index = (int)((EditorApplication.timeSinceStartup - started) / .1) % 6;
            if (explosionImage != null) { explosionImage.sprite = ArtCatalog.Sprite("combat__fx_explosion_" + index.ToString("00")); explosionPoses.Add(explosionImage.sprite); }
            if (fireImage != null) { fireImage.sprite = ArtCatalog.Sprite("combat__fx_firefield_" + index.ToString("00")); firePoses.Add(fireImage.sprite); }
            if (groundMaterial != null) groundMaterial.mainTextureOffset = new Vector2((float)((EditorApplication.timeSinceStartup - started) * .13 % 1), (float)((EditorApplication.timeSinceStartup - started) * .07 % 1));
        }
        private static void SampleActors()
        {
            foreach (var actor in UnityEngine.Object.FindObjectsByType<ArtActor>(FindObjectsSortMode.None))
            {
                if (!poses.ContainsKey(actor.actorId)) poses[actor.actorId] = new HashSet<Sprite>();
                var sprite = actor.GetComponent<SpriteRenderer>().sprite;
                if (sprite != null) poses[actor.actorId].Add(sprite);
            }
        }
        private static void Page(int width, int height)
        {
            if (root != null) UnityEngine.Object.DestroyImmediate(root);
            if (groundMaterial != null) UnityEngine.Object.DestroyImmediate(groundMaterial);
            groundMaterial = null; explosionImage = fireImage = null;
            root = new GameObject("ActualV3ArtReview");
            camera = new GameObject("V3ReviewCamera").AddComponent<Camera>(); camera.transform.SetParent(root.transform);
            camera.orthographic = true; camera.orthographicSize = height / 200f; camera.transform.position = new Vector3(0, 0, -10);
            camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = new Color(.94f, .90f, .80f);
            canvas = new GameObject("V3ReviewCanvas", typeof(Canvas)).GetComponent<Canvas>(); canvas.transform.SetParent(root.transform);
            canvas.renderMode = RenderMode.ScreenSpaceCamera; canvas.worldCamera = camera; canvas.planeDistance = 1;
            canvas.GetComponent<RectTransform>().sizeDelta = new Vector2(width, height); canvas.scaleFactor = 1;
            font = Resources.Load<Font>("DaoFonts/NotoSansCJKsc-Regular");
        }
        private static RectTransform Rect(string name, float x, float y, float width, float height)
        {
            var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rect.SetParent(canvas.transform, false); rect.anchorMin = rect.anchorMax = new Vector2(0, 1); rect.pivot = new Vector2(0, 1);
            rect.anchoredPosition = new Vector2(x, -y); rect.sizeDelta = new Vector2(width, height); return rect;
        }
        private static Image Picture(string id, float x, float y, float width, float height, bool sliced = false)
        {
            var image = Rect(id, x, y, width, height).gameObject.AddComponent<Image>(); image.sprite = ArtCatalog.Sprite(id);
            image.type = sliced ? Image.Type.Sliced : Image.Type.Simple; image.preserveAspect = !sliced; image.raycastTarget = false; return image;
        }
        private static void Label(string text, float x, float y, float width, float height, int size = 22)
        {
            var label = Rect("ReviewLabel", x, y, width, height).gameObject.AddComponent<Text>();
            label.font = font; label.text = text; label.fontSize = size; label.alignment = TextAnchor.MiddleCenter;
            label.color = new Color(.07f, .25f, .20f); label.raycastTarget = false;
        }
        private static void BuildStaticPage(int width, int height)
        {
            Page(width, height); Label("一符镇万妖 · 27项获批静态接入审片", 30, 15, width - 60, 60, 32);
            int columns = width > height ? 9 : 5;
            float cellWidth = (width - 40f) / columns, cellHeight = width > height ? 320 : 290;
            var rows = CharacterStatics();
            for (int i = 0; i < rows.Length; i++)
            {
                float x = 20 + i % columns * cellWidth, y = 90 + i / columns * cellHeight;
                Picture(rows[i].id, x + 8, y, cellWidth - 16, cellHeight - 55);
                Label(rows[i].id.Replace("original-base__", ""), x, y + cellHeight - 55, cellWidth, 48, 15);
            }
        }
        private static void BuildControls(int width, int height)
        {
            Page(width, height); bool portrait = width < height;
            Label("一符镇万妖 · 九宫格 / 十二帧FX / 辅助效果", 20, 15, width - 40, 65, 30);
            for (int i = 0; i < 3; i++)
            {
                float x = portrait ? 60 : 50 + i * 610, y = portrait ? 110 + i * 270 : 120;
                float w = portrait ? 960 : 560, h = portrait ? 240 : 280;
                Picture(NineSliceIds[i], x, y, w, h, true); Label(NineSliceIds[i].Replace("original-base__", ""), x + 30, y + 55, w - 60, h - 100, 24);
            }
            for (int i = 3; i < 5; i++)
            {
                float x = portrait ? 80 : 70 + (i - 3) * 920, y = portrait ? 940 + (i - 3) * 135 : 440;
                float w = portrait ? 920 : 830;
                Picture(NineSliceIds[i], x, y, w, 100, true); Label(i == 3 ? "已批准主按钮 · 伸展检查" : "已批准次按钮 · 伸展检查", x + 30, y + 10, w - 60, 75, 26);
            }
            float fxTop = portrait ? 1210 : 610, cell = portrait ? 164 : 300;
            for (int row = 0; row < 2; row++)
                for (int frame = 0; frame < 6; frame++)
                {
                    string id = "combat__fx_" + (row == 0 ? "explosion_" : "firefield_") + frame.ToString("00");
                    float x = 30 + frame * cell, y = fxTop + row * 165;
                    Picture(id, x, y, cell - 15, 140); Label(frame.ToString(), x, y + 138, cell - 15, 23, 16);
                }
            float utilityY = portrait ? 1580 : 945, utilityWidth = (width - 60f) / 5;
            Picture("fx_gravity_well", 30, utilityY, utilityWidth, 130);
            Picture("look_indicator", 30 + utilityWidth, utilityY, utilityWidth, 130);
            Picture("soft_shadow", 30 + utilityWidth * 2, utilityY, utilityWidth, 130);
            explosionImage = Picture("combat__fx_explosion_00", 30 + utilityWidth * 3, utilityY, utilityWidth, 130);
            fireImage = Picture("combat__fx_firefield_00", 30 + utilityWidth * 4, utilityY, utilityWidth, 130);
        }
        private static void BuildWalkPage(int width, int height)
        {
            Page(width, height); bool portrait = width < height;
            var ground = GameObject.CreatePrimitive(PrimitiveType.Quad); ground.name = "V3ActualRepeatedGround"; ground.transform.SetParent(root.transform);
            ground.transform.position = new Vector3(0, 0, 5); ground.transform.localScale = new Vector3(30, 30, 1);
            groundMaterial = new Material(Shader.Find("Unlit/Texture")); groundMaterial.mainTexture = ArtCatalog.Texture("env_battle_ground_01");
            groundMaterial.mainTextureScale = new Vector2(7.5f, 7.5f); ground.GetComponent<MeshRenderer>().sharedMaterial = groundMaterial;
            int columns = portrait ? 3 : 6;
            for (int i = 0; i < ArtCatalog.Data.actors.Length; i++)
            {
                var row = ArtCatalog.Data.actors[i]; var prefab = Resources.Load<GameObject>("DaoActors/" + row.id);
                if (prefab == null) throw new Exception("Actor prefab missing " + row.id);
                var actor = UnityEngine.Object.Instantiate(prefab, root.transform); actor.GetComponent<ArtActor>().walking = true;
                actor.transform.position = new Vector3((i % columns - (columns - 1) / 2f) * (portrait ? 3.1f : 3f), (portrait ? 5.6f : 1.3f) - i / columns * 3.3f, 0);
            }
            Label("115项获批资源 · 11身份四帧动作与重复地面审片（非战斗）", 20, 15, width - 40, 65, portrait ? 24 : 30);
        }
        private static void Capture(string name, int width, int height)
        {
            var texture = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32); texture.Create();
            var previous = RenderTexture.active; camera.targetTexture = texture;
            canvas.scaleFactor = 1;
            foreach (var text in canvas.GetComponentsInChildren<Text>()) text.SetAllDirty();
            Canvas.ForceUpdateCanvases(); camera.Render(); RenderTexture.active = texture;
            var result = new Texture2D(width, height, TextureFormat.RGB24, false);
            result.ReadPixels(new Rect(0, 0, width, height), 0, 0); result.Apply();
            string file = "IntegrationReports/v3-reference-refresh/captures/" + name + ".png";
            Directory.CreateDirectory(Path.GetDirectoryName(file)); File.WriteAllBytes(file, result.EncodeToPNG()); captures.Add(file);
            camera.targetTexture = null; RenderTexture.active = previous; texture.Release();
            UnityEngine.Object.DestroyImmediate(result); UnityEngine.Object.DestroyImmediate(texture);
        }
        private static void Finish(string failure)
        {
            EditorApplication.update -= Tick; Application.logMessageReceived -= Log; SessionState.SetBool(Active, false);
            bool functional = failure == null && assets.Count == 115 && captures.Count == 6;
            var report = new Report { passed = functional && errors.Count == 0, functionalChecksPassed = functional,
                editorSessionClean = errors.Count == 0, timestampUtc = DateTime.UtcNow.ToString("o"),
                editorVersion = Application.unityVersion, manifestSha256 = manifestHash, failure = failure,
                checkedAssetCount = assets.Count, assetChecks = assets.ToArray(), checks = checks.ToArray(), captureFiles = captures.ToArray(),
                runtimeErrors = errors.Where(e => !e.Contains("UnityEditor.Search.SearchDatabase")).ToArray(),
                editorDiagnostics = errors.Where(e => e.Contains("UnityEditor.Search.SearchDatabase")).ToArray(),
                groundOppositeEdgeDifferenceMax = groundEdgeDifference,
                actualActorCount = poses.Count, actualWalkSpriteCount = poses.Values.Sum(p => p.Count),
                explosionDistinctSpriteCount = explosionPoses.Count, firefieldDistinctSpriteCount = firePoses.Count };
            Directory.CreateDirectory("IntegrationReports/v3-reference-refresh");
            File.WriteAllText("IntegrationReports/v3-reference-refresh/playmode-review.json", JsonUtility.ToJson(report, true));
            EditorApplication.Exit(report.passed ? 0 : 1);
        }
        [Serializable] private class OverrideManifest { public int schemaVersion; public OverrideRow[] assets; }
        [Serializable] private class OverrideRow
        {
            public string id, file, sha256;
            public int[] size;
            public float[] pivot, borderLeftBottomRightTop;
            public bool userAdoptionApproved;
        }
        [Serializable] private class AssetCheck { public string id, sha256, sourceLayer, textureType; public int width, height; public bool passed; }
        [Serializable] private class Report
        {
            public bool passed, functionalChecksPassed, editorSessionClean;
            public string timestampUtc, editorVersion, manifestSha256, failure;
            public int checkedAssetCount, actualActorCount, actualWalkSpriteCount, explosionDistinctSpriteCount, firefieldDistinctSpriteCount, groundOppositeEdgeDifferenceMax;
            public AssetCheck[] assetChecks;
            public string[] checks, captureFiles, runtimeErrors, editorDiagnostics;
            public string method = "Actual Unity Editor PlayMode resource/Sprite/TextureImporter/PNGdecode/Animator/UGUI review with sixCameraRenderTexture captures. Art integration scene, not fullgame gameplay or physical-device validation.";
            public bool realCombatGameplayVerified = false, physicalInputDevicesVerified = false, userFinalVisualApproval = false;
            public string startupWaitLimit = "Initial delayed callback plus minimum1second idle wait; not an explicit Search-ready completion primitive. Current executable run only.";
        }
    }
}
