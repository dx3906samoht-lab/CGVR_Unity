#if UNITY_EDITOR
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Beijing.HanoiMvp.EditorTools
{
    /// <summary>
    /// Editor-only helpers for the minimal runnable desktop MVP.
    /// Menu: "Hanoi MVP / Rebuild Desktop Scene" (also invoked through MCP).
    /// </summary>
    public static class MvpSetup
    {
        public const string ScenePath = "Assets/_Project/Scenes/MvpDesktop.unity";
        public const string MatPath = "Assets/_Project/Materials/MvpTransparent.mat";
        public const string ShaderPath = "Assets/_Project/Shaders/MvpUnlitTransparent.shader";
        public const string WindowsBuildPath = "Builds/Windows/HanoiMvp.exe";

        [MenuItem("Hanoi MVP/Rebuild Desktop Scene")]
        public static void RebuildScene()
        {
            Directory.CreateDirectory("Assets/_Project/Scenes");
            Directory.CreateDirectory("Assets/_Project/Materials");
            AssetDatabase.Refresh();

            Shader sh = Shader.Find("HanoiMvp/UnlitTransparent");
            if (sh == null)
            {
                AssetDatabase.ImportAsset(ShaderPath);
                sh = Shader.Find("HanoiMvp/UnlitTransparent");
            }
            if (sh == null)
            {
                Debug.LogError("[MVP] transparent shader not found: " + ShaderPath);
                return;
            }

            Material mat = AssetDatabase.LoadAssetAtPath<Material>(MatPath);
            if (mat == null)
            {
                mat = new Material(sh);
                mat.SetColor("_Color", new Color(1f, 1f, 1f, 0.5f));
                AssetDatabase.CreateAsset(mat, MatPath);
            }
            else
            {
                mat.shader = sh;
                EditorUtility.SetDirty(mat);
            }
            AssetDatabase.SaveAssets();

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var go = new GameObject("HanoiMvp");
            var game = go.AddComponent<HanoiMvpGame>();
            game.transparentMaterial = mat;
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene, ScenePath);

            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };

            PlayerSettings.productName = "岁序金轮 · 汉诺塔夺宝 MVP";
            PlayerSettings.companyName = "CGVR";
            PlayerSettings.fullScreenMode = FullScreenMode.Windowed;
            PlayerSettings.defaultScreenWidth = 1600;
            PlayerSettings.defaultScreenHeight = 900;
            PlayerSettings.resizableWindow = true;
            PlayerSettings.runInBackground = true;

            AssetDatabase.SaveAssets();
            Debug.Log("[MVP] scene rebuilt: " + ScenePath);
        }

        [MenuItem("Hanoi MVP/Build Windows Player")]
        public static void BuildWindows()
        {
            RebuildScene();
            Directory.CreateDirectory("Builds/Windows");
            var opts = new BuildPlayerOptions
            {
                scenes = new[] { ScenePath },
                locationPathName = WindowsBuildPath,
                target = BuildTarget.StandaloneWindows64,
                options = BuildOptions.None
            };
            var report = BuildPipeline.BuildPlayer(opts);
            Debug.Log("[MVP] build result: " + report.summary.result + " errors=" + report.summary.totalErrors + " size=" + report.summary.totalSize);
        }
    }
}
#endif
