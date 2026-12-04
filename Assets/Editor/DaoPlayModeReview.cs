using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

namespace YifuArt.Editor
{
    // Runs actual PlayMode objects/Animator/UI. Captures use a camera RenderTexture,
    // not fabricated gameplay screenshots; real combat and devices remain unverified.
    public static class DaoPlayModeReview
    {
        private const string Active = "DaoReview.Active";
        private static double started, since, queuedAt;
        private static int stage;
        private static ArtIntegrationPreview preview;
        private static readonly List<string> checks = new List<string>();
        private static readonly List<string> errors = new List<string>();
        private static readonly List<string> captures = new List<string>();
        private static readonly Dictionary<string, HashSet<Sprite>> poses = new Dictionary<string, HashSet<Sprite>>();
        [InitializeOnLoadMethod] private static void Install()
        {
            EditorApplication.playModeStateChanged -= Changed;
            EditorApplication.playModeStateChanged += Changed;
            if (SessionState.GetBool(Active, false) && EditorApplication.isPlaying) Begin();
        }
        public static void Run()
        {
            if (!File.Exists("Assets/Scenes/ArtIntegration.unity")) DaoProjectBuilder.BuildAndValidate();
            EditorSceneManager.OpenScene("Assets/Scenes/ArtIntegration.unity", OpenSceneMode.Single);
            // A fresh Editor's delayed Search initialization must finish before
            // entering Play. Its first-use index setup is skipped while playing.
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
            stage = 0; started = since = EditorApplication.timeSinceStartup;
            checks.Clear(); errors.Clear(); captures.Clear(); poses.Clear();
            Application.logMessageReceived -= Log; Application.logMessageReceived += Log;
            EditorApplication.update -= Tick; EditorApplication.update += Tick;
        }
        private static void Log(string message, string stack, LogType type)
        {
            if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert) errors.Add(message + "\n" + stack);
        }
        private static void Require(bool value, string message)
        {
            if (!value) throw new Exception(message); checks.Add(message);
        }
        private static void Invoke(string method)
        {
            typeof(ArtIntegrationPreview).GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic).Invoke(preview, null);
        }
        private static void Next() { stage++; since = EditorApplication.timeSinceStartup; }
        private static ArtActor[] Actors() { return UnityEngine.Object.FindObjectsByType<ArtActor>(FindObjectsSortMode.None); }
        private static void Sample()
        {
            foreach (var actor in Actors())
            {
                if (!poses.ContainsKey(actor.actorId)) poses[actor.actorId] = new HashSet<Sprite>();
                var sprite = actor.GetComponent<SpriteRenderer>().sprite;
                if (sprite != null) poses[actor.actorId].Add(sprite);
            }
        }
        private static void Tick()
        {
            try
            {
                double age = EditorApplication.timeSinceStartup - since;
                if (EditorApplication.timeSinceStartup - started > 100) throw new TimeoutException("PlayMode review timed out at stage " + stage);
                if (stage == 0 && age > 1)
                {
                    preview = UnityEngine.Object.FindAnyObjectByType<ArtIntegrationPreview>();
                    Require(preview != null, "Runtime preview bootstrap instantiated");
                    var images = UnityEngine.Object.FindObjectsByType<Image>(FindObjectsSortMode.None);
                    Require(images.Any(i => i.sprite == ArtCatalog.Sprite("branding__yifu-zhen-wanyao-logo-primary")), "Menu displays adopted logo");
                    foreach (string id in new[] { "hero_daotong", "hero_lingyi", "hero_leixiu" })
                        Require(images.Any(i => i.sprite == ArtCatalog.Sprite(ArtCatalog.Actor(id).staticArt)), "Menu displays " + id);
                    preview.ConfigureEditorCapture(false); Next();
                }
                else if (stage == 1 && age > .5) { Capture("menu-landscape", 1920, 1080); preview.ConfigureEditorCapture(true); Next(); }
                else if (stage == 2 && age > .5) { Capture("menu-portrait", 1080, 1920); preview.ConfigureEditorCapture(false); Invoke("ShowAllActors"); Next(); }
                else if (stage == 3 && age > .5) { Require(Actors().Length == 11, "Eleven instantiated actor prefabs"); poses.Clear(); Next(); }
                else if (stage == 4)
                {
                    Sample();
                    if (age > 1.4)
                    {
                        Require(poses.Count == 11 && poses.Values.All(v => v.Count == 4), "All eleven Animator loops rendered four distinct sprites");
                        Capture("actors-landscape", 1920, 1080);
                        var button = UnityEngine.Object.FindObjectsByType<Button>(FindObjectsSortMode.None)
                            .First(b => b.GetComponentsInChildren<Text>().Any(t => t.text == "正常速度"));
                        button.onClick.Invoke(); Next();
                    }
                }
                else if (stage == 5 && age > .5)
                {
                    Require(Actors().Length == 11 && Actors().All(a => Mathf.Approximately(a.playbackSpeed, .5f) && Mathf.Approximately(a.GetComponent<Animator>().speed, .5f)), "Half-speed UI route updates all eleven Animator speeds");
                    preview.ConfigureEditorCapture(true); Next();
                }
                else if (stage == 6 && age > .5) { Capture("actors-portrait-half", 1080, 1920); preview.ConfigureEditorCapture(false); Invoke("ShowMovement"); Next(); }
                else if (stage == 7 && age > .5)
                {
                    var actor = Actors().Single();
                    preview.ApplyMovement(new Vector2(-1, 0));
                    Require(actor.walking && actor.GetComponent<SpriteRenderer>().flipX, "Movement command sets walking and left flip");
                    preview.ApplyMovement(new Vector2(2, 0));
                    Require(!actor.GetComponent<SpriteRenderer>().flipX, "Right movement restores right-facing sprite");
                    preview.ApplyMovement(Vector2.zero); Require(!actor.walking, "Stop command clears walking");
                    preview.ApplyMovement(new Vector2(150, 120));
                    var ground = GameObject.Find("RepeatedGround");
                    Vector3 offset = actor.transform.position - ground.transform.position;
                    Require(Mathf.Abs(offset.x) < 4.01f && Mathf.Abs(offset.y) < 4.01f, "Ground follows beyond the old 100-unit boundary");
                    Require(Mathf.Approximately(ground.transform.position.x % 4f, 0) && Mathf.Approximately(ground.transform.position.y % 4f, 0), "Ground moves by whole texture repeats without UV phase jumps");
                    Next();
                }
                else if (stage == 8 && age > .5) { Capture("movement-far-landscape", 1920, 1080); Finish(errors.Count == 0, null); }
            }
            catch (Exception e) { Finish(false, e.ToString()); }
        }
        private static void Capture(string name, int width, int height)
        {
            var camera = Camera.main; var canvas = UnityEngine.Object.FindAnyObjectByType<Canvas>();
            var texture = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32); texture.Create();
            var oldTarget = camera.targetTexture; var oldActive = RenderTexture.active;
            var oldMode = canvas.renderMode; var oldWorldCamera = canvas.worldCamera;
            var scaler = canvas.GetComponent<CanvasScaler>(); bool oldScalerEnabled = scaler.enabled; float oldScale = canvas.scaleFactor;
            scaler.enabled = false;
            camera.targetTexture = texture; canvas.renderMode = RenderMode.ScreenSpaceCamera; canvas.worldCamera = camera; canvas.planeDistance = 1;
            canvas.scaleFactor = 1;
            foreach (var text in canvas.GetComponentsInChildren<Text>()) text.SetAllDirty();
            Canvas.ForceUpdateCanvases(); camera.Render(); RenderTexture.active = texture;
            var result = new Texture2D(width, height, TextureFormat.RGB24, false);
            result.ReadPixels(new Rect(0, 0, width, height), 0, 0); result.Apply();
            string file = "IntegrationReports/captures/" + name + ".png";
            Directory.CreateDirectory("IntegrationReports/captures"); File.WriteAllBytes(file, result.EncodeToPNG()); captures.Add(file);
            canvas.renderMode = oldMode; canvas.worldCamera = oldWorldCamera; camera.targetTexture = oldTarget; RenderTexture.active = oldActive;
            canvas.scaleFactor = oldScale; scaler.enabled = oldScalerEnabled;
            UnityEngine.Object.DestroyImmediate(result); texture.Release(); UnityEngine.Object.DestroyImmediate(texture);
        }
        private static void Finish(bool passed, string failure)
        {
            EditorApplication.update -= Tick; Application.logMessageReceived -= Log; SessionState.SetBool(Active, false);
            var report = new Report { passed = passed, editorVersion = Application.unityVersion, timestampUtc = DateTime.UtcNow.ToString("o"),
                checks = checks.ToArray(), runtimeErrors = errors.Where(e => !e.Contains("UnityEditor.Search.SearchDatabase")).ToArray(),
                editorDiagnostics = errors.Where(e => e.Contains("UnityEditor.Search.SearchDatabase")).ToArray(),
                functionalChecksPassed = failure == null && checks.Count == 13,
                editorSessionClean = errors.Count == 0,
                captureFiles = captures.ToArray(), failure = failure,
                method = "Actual Unity Editor PlayMode; live Animator/UI; camera RenderTexture captures at1920x1080 and1080x1920. Movement invoked through the same controller method, not physical input devices." };
            File.WriteAllText("IntegrationReports/playmode-review.json", JsonUtility.ToJson(report, true));
            EditorApplication.Exit(passed ? 0 : 1);
        }
        [Serializable] private class Report
        {
            public bool passed;
            public string editorVersion, timestampUtc, method, failure;
            public string[] checks, runtimeErrors, editorDiagnostics, captureFiles;
            public bool functionalChecksPassed, editorSessionClean;
            public bool realCombatGameplayVerified = false, physicalInputDevicesVerified = false, userVisualApproval = false;
        }
    }
}
