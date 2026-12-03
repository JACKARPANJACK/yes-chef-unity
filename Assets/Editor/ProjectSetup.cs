#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEditor.Build.Reporting;

namespace YesChef.Editor
{
    public static class ProjectSetup
    {
        [MenuItem("Yes Chef/Create Main Scene")]
        public static void CreateMainScene()
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            new GameObject("Yes Chef Game").AddComponent<YesChefGame>();
            EditorSceneManager.SaveScene(scene, "Assets/Main.unity");
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene("Assets/Main.unity", true) };
            AssetDatabase.SaveAssets();
        }

        [MenuItem("Yes Chef/Build WebGL for GitHub Pages")]
        public static void BuildWebGL()
        {
            if (!BuildPipeline.IsBuildTargetSupported(BuildTargetGroup.WebGL, BuildTarget.WebGL))
                throw new System.InvalidOperationException("Install Web Build Support for this Unity editor.");

            var options = new BuildPlayerOptions
            {
                scenes = new[] { "Assets/Main.unity" },
                locationPathName = "Builds/WebGL",
                target = BuildTarget.WebGL,
                options = BuildOptions.None
            };
            BuildReport report = BuildPipeline.BuildPlayer(options);
            if (report.summary.result != BuildResult.Succeeded)
                throw new System.Exception("WebGL build failed: " + report.summary.result);
            Debug.Log("YES_CHEF_WEBGL_BUILD_OK " + report.summary.totalSize);
        }

        public static void BuildWindows()
        {
            var options = new BuildPlayerOptions
            {
                scenes = new[] { "Assets/Main.unity" },
                locationPathName = "Builds/Windows/YesChef.exe",
                target = BuildTarget.StandaloneWindows64,
                options = BuildOptions.None
            };
            BuildReport report = BuildPipeline.BuildPlayer(options);
            if (report.summary.result != BuildResult.Succeeded) throw new System.Exception("Windows build failed: " + report.summary.result);
            Debug.Log("YES_CHEF_WINDOWS_BUILD_OK " + report.summary.totalSize);
        }
    }
}
#endif
