using UnityEditor;
using UnityEngine;

/// <summary>
/// Sets the game's name shown on the headset (Library and the app title) to "Maze Game".
/// Runs once when Unity loads the scripts; does nothing if the name is already set.
/// </summary>
[InitializeOnLoad]
static class GameNameSetup
{
    const string GameName = "Maze Game";

    static GameNameSetup()
    {
        if (PlayerSettings.productName == GameName) return;

        PlayerSettings.productName = GameName;
        AssetDatabase.SaveAssets();
        Debug.Log($"[GameNameSetup] Game name set to '{GameName}'. Rebuild to see it on the headset.");
    }
}
