using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace Stormwatch.Editor
{
    public static class BuildStormwatch
    {
        private const string ScenePath = "Assets/Scenes/StormwatchMain.unity";
        private const string BuildOutputExe = "Builds/StormwatchSAR/StormwatchSAR.exe";

        [MenuItem("Stormwatch/Build Windows Executable")]
        public static void BuildWindows()
        {
            Debug.Log("[Stormwatch] Starting automated Unity 6 URP build...");

            // 1. Configure PlayerSettings
            PlayerSettings.companyName = "Antigravity";
            PlayerSettings.productName = "破浪救援 Stormwatch SAR";
            PlayerSettings.colorSpace = ColorSpace.Linear;
            PlayerSettings.fullScreenMode = FullScreenMode.FullScreenWindow;
            PlayerSettings.defaultScreenWidth = 1920;
            PlayerSettings.defaultScreenHeight = 1080;
            PlayerSettings.defaultIsNativeResolution = true;
            PlayerSettings.resizableWindow = false;
            PlayerSettings.runInBackground = true;

            // Custom Stormwatch SAR application icon
            var appIcon = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/AppIcon.png");
            if (appIcon != null)
            {
                PlayerSettings.SetIconsForTargetGroup(BuildTargetGroup.Unknown, new[] { appIcon });
                Debug.Log("[Stormwatch] Assigned custom AppIcon.png to Standalone player settings.");
            }

            // 2. Ensure ALL custom shaders & URP shaders are registered in Always Included Shaders
            //    so Shader.Find() NEVER strips them in standalone Windows build!
            RegisterAlwaysIncludedShaders(new[]
            {
                "Stormwatch/GerstnerWaveOcean",
                "Stormwatch/AtmosphericSky",
                "Stormwatch/PhotorealSky",
                "Stormwatch/PhotorealPBR",
                "Stormwatch/PhotorealFoliage",
                "Stormwatch/VolumetricBeam",
                "Stormwatch/SoftAdditive",
                "Stormwatch/IslandRock",
                "Universal Render Pipeline/Lit",
                "Sprites/Default",
            });

            // 3. Create clean Main Scene containing GameBootstrap
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var bootGo = new GameObject("StormwatchBootstrap");
            bootGo.AddComponent<GameBootstrap>();
            var camGo = new GameObject("Main Camera");
            camGo.tag = "MainCamera";
            camGo.AddComponent<Camera>();
            camGo.AddComponent<AudioListener>();

            Directory.CreateDirectory(Path.GetDirectoryName(ScenePath));
            EditorSceneManager.SaveScene(scene, ScenePath);

            EditorBuildSettings.scenes = new[]
            {
                new EditorBuildSettingsScene(ScenePath, true)
            };

            // 4. Configure URP asset to high-quality PC renderer
            var pcRp = AssetDatabase.LoadAssetAtPath<RenderPipelineAsset>("Assets/Settings/PC_RPAsset.asset");
            if (pcRp != null)
            {
                GraphicsSettings.defaultRenderPipeline = pcRp;
                QualitySettings.renderPipeline = pcRp;
            }
            AssetDatabase.SaveAssets();

            // 5. Build Standalone Windows 64-bit player
            string outDir = Path.GetDirectoryName(BuildOutputExe);
            if (Directory.Exists(outDir)) Directory.Delete(outDir, true);
            Directory.CreateDirectory(outDir);

            var opts = new BuildPlayerOptions
            {
                scenes = new[] { ScenePath },
                locationPathName = BuildOutputExe,
                target = BuildTarget.StandaloneWindows64,
                options = BuildOptions.None
            };

            var report = BuildPipeline.BuildPlayer(opts);
            Debug.Log($"[Stormwatch] Build result: {report.summary.result}, errors: {report.summary.totalErrors}, size: {report.summary.totalSize / (1024 * 1024)} MB");

            if (report.summary.result != UnityEditor.Build.Reporting.BuildResult.Succeeded)
            {
                EditorApplication.Exit(1);
            }
            else
            {
                EditorApplication.Exit(0);
            }
        }

        private static void RegisterAlwaysIncludedShaders(string[] shaderNames)
        {
            var gs = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/GraphicsSettings.asset")[0];
            var so = new SerializedObject(gs);
            var prop = so.FindProperty("m_AlwaysIncludedShaders");
            if (prop == null) return;

            foreach (var name in shaderNames)
            {
                var sh = Shader.Find(name);
                if (sh == null)
                {
                    Debug.LogWarning("[Stormwatch] Shader not found during registration: " + name);
                    continue;
                }
                bool exists = false;
                for (int i = 0; i < prop.arraySize; i++)
                {
                    if (prop.GetArrayElementAtIndex(i).objectReferenceValue == sh)
                    {
                        exists = true;
                        break;
                    }
                }
                if (!exists)
                {
                    int idx = prop.arraySize;
                    prop.InsertArrayElementAtIndex(idx);
                    prop.GetArrayElementAtIndex(idx).objectReferenceValue = sh;
                    Debug.Log("[Stormwatch] Registered AlwaysIncludedShader: " + name);
                }
            }
            so.ApplyModifiedPropertiesWithoutUndo();
        }
    }
}
