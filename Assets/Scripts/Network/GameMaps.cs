using UnityEngine.SceneManagement;

public static class GameMaps
{
    public static readonly string[] Names = { "Office", "Corporate Area", "Apartment" };
    public static readonly string[] ScenePaths = {
        "Assets/Scenes/Office.unity",
        "Assets/Scenes/Corporate Area.unity",
        "Assets/Scenes/Apartment.unity"
    };
    public static int Validate(int index) => index >= 0 && index < ScenePaths.Length ? index : 0;
    public static bool IsGameplayScene(string path) => System.Array.IndexOf(ScenePaths, path) >= 0;
    public static bool IsGameplayName(string name) => System.Array.IndexOf(Names, name) >= 0;
    public static int BuildIndex(int index) => SceneUtility.GetBuildIndexByScenePath(ScenePaths[Validate(index)]);
}
