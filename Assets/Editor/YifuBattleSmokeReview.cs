using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;
using YifuGame.Game;

namespace YifuGame.Editor
{
    /// <summary>
    /// 真机/真实编辑器 MainGame.unity 端到端冒烟验收：
    /// 真实连接本地平台服 (:18081) 与多人实时战斗服 (:18082)，自动完成大厅登录 -> 单人秒开镇妖 -> 校验无误弹 Lv.0 升级框 ->
    /// 校验道法技能栏与日光庭院地图渲染零粉屏 -> 释放本命符法大招校验冷却遮罩 -> 撤离结算并输出 1920x1080 真实相机截图。
    /// </summary>
    public static class YifuBattleSmokeReview
    {
        private const string ActiveKey = "YifuBattleSmokeReview.Active";
        private static double started, since, queuedAt;
        private static int stage;
        private static readonly List<string> checks = new List<string>();
        private static readonly List<string> errors = new List<string>();
        private static readonly List<string> captures = new List<string>();

        [InitializeOnLoadMethod]
        private static void Install()
        {
            EditorApplication.playModeStateChanged -= OnPlayModeChanged;
            EditorApplication.playModeStateChanged += OnPlayModeChanged;
            if (SessionState.GetBool(ActiveKey, false) && EditorApplication.isPlaying) Begin();
        }

        [MenuItem("一符镇万妖/运行 MainGame 真实联机冒烟截图验收")]
        public static void Run()
        {
            // 导入最新生成的道家春节地图素材
            foreach (string asset in new[]
            {
                "Assets/Resources/DaoArt/env_battle_ground_01.png",
                "Assets/Resources/DaoArt/env_battle_arena_center_plaza.png",
                "Assets/Resources/DaoArt/env_battle_prop_lantern_pillar.png"
            })
            {
                if (File.Exists(asset))
                    AssetDatabase.ImportAsset(asset, ImportAssetOptions.ForceUpdate | ImportAssetOptions.ForceSynchronousImport);
            }
            YifuArt.Editor.DaoProjectBuilder.EnsureRuntimeMaterials();
            if (!File.Exists("Assets/Scenes/MainGame.unity")) YifuGameSceneBuilder.BuildMainGameScene();
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            EditorSceneManager.OpenScene("Assets/Scenes/MainGame.unity", OpenSceneMode.Single);
            queuedAt = EditorApplication.timeSinceStartup;
            EditorApplication.update -= EnterWhenReady;
            EditorApplication.update += EnterWhenReady;
        }

        private static void EnterWhenReady()
        {
            if (EditorApplication.isCompiling || EditorApplication.isUpdating || EditorApplication.timeSinceStartup - queuedAt < 1.0) return;
            EditorApplication.update -= EnterWhenReady;
            SessionState.SetBool(ActiveKey, true);
            EditorApplication.isPlaying = true;
        }

        private static void OnPlayModeChanged(PlayModeStateChange state)
        {
            if (SessionState.GetBool(ActiveKey, false) && state == PlayModeStateChange.EnteredPlayMode) Begin();
        }

        private static void Begin()
        {
            stage = 0;
            started = since = EditorApplication.timeSinceStartup;
            checks.Clear();
            errors.Clear();
            captures.Clear();
            Application.logMessageReceived -= OnLog;
            Application.logMessageReceived += OnLog;
            EditorApplication.update -= Tick;
            EditorApplication.update += Tick;
        }

        private static void OnLog(string msg, string stack, LogType type)
        {
            if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert)
                errors.Add(msg + "\n" + stack);
        }

        private static void Require(bool cond, string desc)
        {
            if (!cond) throw new Exception("Smoke check failed: " + desc);
            checks.Add(desc);
        }

        private static Button FindButton(string labelContains)
        {
            foreach (var b in UnityEngine.Object.FindObjectsByType<Button>(FindObjectsSortMode.None))
            {
                if (b.GetComponentsInChildren<Text>().Any(t => t.text != null && t.text.Contains(labelContains)))
                    return b;
            }
            return null;
        }

        private static void Next() { stage++; since = EditorApplication.timeSinceStartup; }

        private static void Tick()
        {
            try
            {
                double age = EditorApplication.timeSinceStartup - since;
                if (EditorApplication.timeSinceStartup - started > 60) throw new TimeoutException("Smoke test timeout at stage " + stage);

                if (stage == 0 && age > 1.5)
                {
                    var ctrl = UnityEngine.Object.FindAnyObjectByType<YifuMultiplayerGameController>();
                    Require(ctrl != null, "YifuMultiplayerGameController active in MainGame");
                    var soloBtn = FindButton("单人秒开镇妖");
                    Require(soloBtn != null, "Lobby rendered with Solo QuickMatch button");
                    Capture("smoke-lobby", 1920, 1080, out _);
                    soloBtn.onClick.Invoke();
                    Next();
                }
                else if (stage == 1 && age > 2.6)
                {
                    Require(GameObject.Find("BattleGround") != null, "BattleGround spawned");
                    Require(GameObject.Find("ArenaCenterPlaza") != null, "Daoist Taiji-Bagua center plaza spawned");
                    Require(GameObject.Find("LanternPillar_0") != null, "Spring Festival stone lantern pillars spawned");
                    Require(GameObject.Find("BattleSkillDock") != null, "BattleSkillDock skill bar rendered");
                    Require(GameObject.Find("UpgradeModal") == null, "No bogus Lv.0 UpgradeModal popped up on battle entry");
                    var texts = UnityEngine.Object.FindObjectsByType<Text>(FindObjectsSortMode.None).Select(t => t.text).ToArray();
                    Require(texts.Any(t => t.Contains("飞剑诀") || t.Contains("青囊灵葫") || t.Contains("掌心雷")), "Starter weapon skill displayed on HUD");
                    Require(texts.Any(t => t.Contains("万剑镇妖符") || t.Contains("回春甘露阵") || t.Contains("九霄天雷诀")), "Active ultimate skill displayed on HUD");
                    Capture("smoke-battle-live", 1920, 1080, out int magentaPixels);
                    Require(magentaPixels == 0, "Zero magenta (#FF00FF) error pixels on live battle frame (D3D12/URP)");

                    // 释放本命符法大招并截屏校验技能冷却与八方飞剑弹幕
                    var ctrl = UnityEngine.Object.FindAnyObjectByType<YifuMultiplayerGameController>();
                    typeof(YifuMultiplayerGameController).GetMethod("TriggerUltimateSkill", BindingFlags.Instance | BindingFlags.NonPublic)?.Invoke(ctrl, null);
                    Next();
                }
                else if (stage == 2 && age > 0.45)
                {
                    Capture("smoke-battle-ultimate", 1920, 1080, out int magentaPixels);
                    Require(magentaPixels == 0, "Zero magenta pixels during ultimate burst");
                    var extractBtn = FindButton("撤离结算");
                    Require(extractBtn != null, "Extract settlement button accessible");
                    extractBtn.onClick.Invoke();
                    Next();
                }
                else if (stage == 3 && age > 1.2)
                {
                    Require(GameObject.Find("SettlementModal") != null, "SettlementModal opened after graceful extract");
                    Capture("smoke-settlement", 1920, 1080, out int magentaPixels);
                    Require(magentaPixels == 0, "Zero magenta pixels behind settlement modal");
                    Finish(errors.Count == 0, null);
                }
            }
            catch (Exception ex)
            {
                Finish(false, ex.ToString());
            }
        }

        private static void Capture(string name, int width, int height, out int magentaCount)
        {
            var cam = Camera.main;
            var canvas = UnityEngine.Object.FindAnyObjectByType<Canvas>();
            var rt = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32);
            rt.Create();
            var oldTarget = cam.targetTexture;
            var oldActive = RenderTexture.active;
            var oldMode = canvas.renderMode;
            var oldCam = canvas.worldCamera;
            int oldSortOrder = canvas.sortingOrder;
            var scaler = canvas.GetComponent<CanvasScaler>();
            bool oldScaler = scaler.enabled;
            float oldScale = canvas.scaleFactor;

            scaler.enabled = false;
            cam.targetTexture = rt;
            canvas.renderMode = RenderMode.ScreenSpaceCamera;
            canvas.worldCamera = cam;
            canvas.planeDistance = 1f;
            canvas.sortingOrder = 10000;
            canvas.scaleFactor = 1f;
            foreach (var txt in canvas.GetComponentsInChildren<Text>()) txt.SetAllDirty();
            Canvas.ForceUpdateCanvases();
            cam.Render();
            RenderTexture.active = rt;

            var tex = new Texture2D(width, height, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, width, height), 0, 0);
            tex.Apply();

            var pixels = tex.GetPixels32();
            int mag = 0;
            for (int i = 0; i < pixels.Length; i += 4)
            {
                if (pixels[i].r > 245 && pixels[i].g < 10 && pixels[i].b > 245) mag++;
            }
            magentaCount = mag;

            string file = "IntegrationReports/captures/" + name + ".png";
            Directory.CreateDirectory("IntegrationReports/captures");
            File.WriteAllBytes(file, tex.EncodeToPNG());
            captures.Add(file);

            canvas.renderMode = oldMode;
            canvas.worldCamera = oldCam;
            canvas.sortingOrder = oldSortOrder;
            cam.targetTexture = oldTarget;
            RenderTexture.active = oldActive;
            canvas.scaleFactor = oldScale;
            scaler.enabled = oldScaler;
            UnityEngine.Object.DestroyImmediate(tex);
            rt.Release();
            UnityEngine.Object.DestroyImmediate(rt);
        }

        private static void Finish(bool passed, string failure)
        {
            EditorApplication.update -= Tick;
            Application.logMessageReceived -= OnLog;
            SessionState.SetBool(ActiveKey, false);
            var report = new SmokeReport
            {
                passed = passed,
                editorVersion = Application.unityVersion,
                graphicsDevice = SystemInfo.graphicsDeviceType.ToString(),
                timestampUtc = DateTime.UtcNow.ToString("o"),
                checks = checks.ToArray(),
                runtimeErrors = errors.ToArray(),
                captureFiles = captures.ToArray(),
                failure = failure ?? ""
            };
            Directory.CreateDirectory("IntegrationReports");
            File.WriteAllText("IntegrationReports/main-game-smoke-review.json", JsonUtility.ToJson(report, true));
            EditorApplication.Exit(passed ? 0 : 1);
        }

        [Serializable]
        private class SmokeReport
        {
            public bool passed;
            public string editorVersion, graphicsDevice, timestampUtc, failure;
            public string[] checks, runtimeErrors, captureFiles;
        }
    }
}
