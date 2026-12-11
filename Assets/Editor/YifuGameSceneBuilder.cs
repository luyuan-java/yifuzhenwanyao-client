using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using YifuGame.Game;
using YifuGame.Network;

namespace YifuGame.Editor
{
    /// <summary>
    /// 一键配置 URP 渲染管线并生成《一符镇万妖》跨平台多人联机主场景 MainGame.unity，
    /// 确保 Unity 7000/6000 下 2D 相机正常渲染，且场景中完整挂载 MainCamera、UGUI EventSystem + StandaloneInputModule 与多人联机主控脚本。
    /// </summary>
    public static class YifuGameSceneBuilder
    {
        private const string MainScenePath = "Assets/Scenes/MainGame.unity";
        private const string ArtScenePath = "Assets/Scenes/ArtIntegration.unity";
        private const string UrpRendererPath = "Assets/Settings/YifuURPAsset_Renderer.asset";
        private const string UrpAssetPath = "Assets/Settings/YifuURPAsset.asset";

        [MenuItem("一符镇万妖/生成跨平台多人联机主场景 (MainGame)")]
        public static void BuildMainGameScene()
        {
            EnsureUrpPipelineAssigned();
            YifuArt.Editor.DaoProjectBuilder.EnsureRuntimeMaterials();

            Directory.CreateDirectory("Assets/Scenes");
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            var camGo = new GameObject("Main Camera", typeof(Camera), typeof(AudioListener));
            camGo.tag = "MainCamera";
            var cam = camGo.GetComponent<Camera>();
            cam.orthographic = true;
            cam.orthographicSize = 5.6f;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.92f, 0.89f, 0.79f);
            camGo.transform.position = new Vector3(0, 0, -10);

            // 强制在场景层级挂载 UGUI EventSystem + StandaloneInputModule，保障键鼠/触控/手柄焦点导航
            new GameObject("EventSystem", typeof(EventSystem), typeof(StandaloneInputModule));

            var controllerGo = new GameObject("YifuMultiplayerGameController",
                typeof(YifuWebSocketClient), typeof(YifuMultiplayerGameController));
            controllerGo.GetComponent<YifuMultiplayerGameController>().platformHttpBaseUrl = "http://127.0.0.1:18081";

            EditorSceneManager.SaveScene(scene, MainScenePath);

            var buildScenes = new System.Collections.Generic.List<EditorBuildSettingsScene>
            {
                new EditorBuildSettingsScene(MainScenePath, true)
            };
            if (File.Exists(ArtScenePath))
            {
                buildScenes.Add(new EditorBuildSettingsScene(ArtScenePath, true));
            }
            EditorBuildSettings.scenes = buildScenes.ToArray();
            PlayerSettings.productName = "一符镇万妖";
            AssetDatabase.SaveAssets();

            Directory.CreateDirectory("IntegrationReports");
            File.WriteAllText("IntegrationReports/main-game-scene-build.json",
                "{\"ok\":true,\"scene\":\"" + MainScenePath + "\",\"hasEventSystem\":true,\"hasUrpAsset\":true,\"unityVersion\":\"" + Application.unityVersion + "\",\"timestampUtc\":\"" + DateTime.UtcNow.ToString("o") + "\"}\n");
            Debug.Log("Yifu MainGame scene and URP pipeline built successfully with EventSystem and MultiplayerController.");
        }

        [MenuItem("一符镇万妖/构建 WebGL 多人客户端 (Builds/WebGL)")]
        public static void BuildWebGLClient()
        {
            BuildMainGameScene();

            PlayerSettings.insecureHttpOption = InsecureHttpOption.AlwaysAllowed;
            PlayerSettings.runInBackground = true;
            PlayerSettings.defaultWebScreenWidth = 1280;
            PlayerSettings.defaultWebScreenHeight = 720;
            YifuArt.Editor.YifuBuildAndAtlasOptimizer.ApplyBuildOptimizations();
            PlayerSettings.WebGL.compressionFormat = WebGLCompressionFormat.Gzip;
            PlayerSettings.WebGL.decompressionFallback = false;
            PlayerSettings.WebGL.dataCaching = true;
            PlayerSettings.WebGL.exceptionSupport = WebGLExceptionSupport.ExplicitlyThrownExceptionsOnly;
            PlayerSettings.WebGL.template = "PROJECT:YifuResponsive";

            string outputDir = "Builds/WebGL";
            Directory.CreateDirectory(outputDir);
            var options = new BuildPlayerOptions
            {
                scenes = new[] { MainScenePath },
                locationPathName = outputDir,
                target = BuildTarget.WebGL,
                options = BuildOptions.None
            };

            var report = BuildPipeline.BuildPlayer(options);
            Directory.CreateDirectory("IntegrationReports");
            File.WriteAllText("IntegrationReports/webgl-build-report.json",
                "{\"ok\":" + (report.summary.result == UnityEditor.Build.Reporting.BuildResult.Succeeded ? "true" : "false") +
                ",\"result\":\"" + report.summary.result +
                "\",\"outputPath\":\"" + outputDir +
                "\",\"totalSizeBytes\":" + report.summary.totalSize +
                ",\"totalErrors\":" + report.summary.totalErrors +
                ",\"totalWarnings\":" + report.summary.totalWarnings +
                ",\"unityVersion\":\"" + Application.unityVersion +
                "\",\"timestampUtc\":\"" + DateTime.UtcNow.ToString("o") + "\"}\n");

            if (report.summary.result != UnityEditor.Build.Reporting.BuildResult.Succeeded)
            {
                throw new Exception("WebGL build failed: " + report.summary.result + " (errors=" + report.summary.totalErrors + ")");
            }
            Debug.Log("Yifu WebGL client built cleanly to " + outputDir + " (" + report.summary.totalSize + " bytes).");
        }

        private static void EnsureUrpPipelineAssigned()
        {
            Directory.CreateDirectory("Assets/Settings");
            var urpAsset = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(UrpAssetPath);
            if (urpAsset == null)
            {
                var rendererData = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(UrpRendererPath);
                if (rendererData == null)
                {
                    rendererData = ScriptableObject.CreateInstance<UniversalRendererData>();
                    AssetDatabase.CreateAsset(rendererData, UrpRendererPath);
                }
                urpAsset = UniversalRenderPipelineAsset.Create(rendererData);
                AssetDatabase.CreateAsset(urpAsset, UrpAssetPath);
                AssetDatabase.SaveAssets();
            }

            GraphicsSettings.defaultRenderPipeline = urpAsset;
            int prevLevel = QualitySettings.GetQualityLevel();
            for (int i = 0; i < QualitySettings.names.Length; i++)
            {
                QualitySettings.SetQualityLevel(i, false);
                QualitySettings.renderPipeline = urpAsset;
            }
            QualitySettings.SetQualityLevel(prevLevel, false);
        }
    }
}
