using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// One-click Quest (Android) build.
///   Menu: Build > Build And Run on Quest   (builds, installs and starts it on the connected headset)
///   Menu: Build > Build Quest APK          (just builds Builds/Quest/Game.apk)
///   Command line: Unity.exe -batchmode -quit -projectPath . -buildTarget Android -executeMethod QuestBuild.BuildBatch
/// Uses the enabled scenes of File > Build Profiles > Scene List, in that order.
/// </summary>
public static class QuestBuild
{
    public const string ApkPath = "Builds/Quest/Game.apk";

    [MenuItem("Build/Build And Run on Quest")]
    public static void BuildAndRunMenu() => Build(true);

    [MenuItem("Build/Build Quest APK")]
    public static void BuildMenu() => Build(false);

    /// <summary>Entry point for command-line builds.</summary>
    public static void BuildBatch()
    {
        if (!Build(false)) EditorApplication.Exit(1);
    }

    static bool Build(bool run)
    {
        string[] scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray();
        if (scenes.Length == 0)
        {
            Debug.LogError("[QuestBuild] No enabled scenes in the Build Profiles scene list.");
            return false;
        }

        Directory.CreateDirectory(Path.GetDirectoryName(ApkPath));

        var options = new BuildPlayerOptions
        {
            scenes = scenes,
            locationPathName = ApkPath,
            target = BuildTarget.Android,
            targetGroup = BuildTargetGroup.Android,
            options = run ? BuildOptions.AutoRunPlayer : BuildOptions.None,
        };

        Debug.Log("[QuestBuild] Building scenes: " + string.Join(", ", scenes));
        BuildReport report = BuildPipeline.BuildPlayer(options);
        BuildSummary summary = report.summary;

        if (summary.result == BuildResult.Succeeded)
        {
            Debug.Log($"[QuestBuild] Done: {Path.GetFullPath(ApkPath)} ({summary.totalSize / (1024 * 1024)} MB, {summary.totalTime})");
            return true;
        }

        Debug.LogError($"[QuestBuild] Build {summary.result} with {summary.totalErrors} error(s). See the Console above.");
        return false;
    }
}

/// <summary>
/// Removes the XR Interaction / Device Simulator from every scene in a player build.
/// It is only a desktop testing tool and would interfere with the real headset.
/// Play mode in the editor is not affected.
/// </summary>
class StripXRSimulatorFromBuild : IProcessSceneWithReport
{
    public int callbackOrder => 0;

    public void OnProcessScene(Scene scene, BuildReport report)
    {
        if (report == null) return;   // entering Play mode, not building

        foreach (GameObject root in scene.GetRootGameObjects())
        {
            foreach (MonoBehaviour mb in root.GetComponentsInChildren<MonoBehaviour>(true))
            {
                if (mb == null) continue;
                string typeName = mb.GetType().Name;
                if (typeName == "XRInteractionSimulator" || typeName == "XRDeviceSimulator")
                {
                    Debug.Log($"[QuestBuild] Removed '{mb.gameObject.name}' (XR simulator) from {scene.name} in the build.");
                    Object.DestroyImmediate(mb.gameObject);
                    break;
                }
            }
        }
    }
}
