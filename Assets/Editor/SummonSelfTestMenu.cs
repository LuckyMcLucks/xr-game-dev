using UnityEditor;
using UnityEditor.SceneManagement;

public static class SummonSelfTestMenu
{
    [MenuItem("Tests/Run Summon Self-Test")]
    static void Run()
    {
        if (EditorApplication.isPlaying) return;
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

        SessionState.SetBool(SummonSelfTest.RequestKey, true);
        EditorApplication.isPlaying = true;
    }
}
