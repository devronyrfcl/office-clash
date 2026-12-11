using System.Collections;
using Fusion;
using UnityEngine.SceneManagement;

// Reports Fusion's real Unity scene-loading progress to the match overlay.
public class MatchSceneManager : NetworkSceneManagerDefault
{
    MatchLoadingScreen loading;
    UnityEngine.GameObject loadingTemplate;
    int targetSceneIndex;
    public void Configure(UnityEngine.GameObject template, int sceneIndex) { loadingTemplate = template; targetSceneIndex = sceneIndex; }
    bool IsTarget(SceneRef scene) => scene.IsIndex && (scene.AsIndex == targetSceneIndex || GameMaps.IsGameplayScene(SceneUtility.GetScenePathByBuildIndex(scene.AsIndex)));
    protected override IEnumerator LoadSceneCoroutine(SceneRef sceneRef, NetworkLoadSceneParameters sceneParams)
    {
        if (IsTarget(sceneRef) && loading == null) loading = MatchLoadingScreen.Create(loadingTemplate);
        yield return base.LoadSceneCoroutine(sceneRef, sceneParams);
    }
    protected override void OnLoadSceneProgress(SceneRef sceneRef, float progress)
    {
        base.OnLoadSceneProgress(sceneRef, progress);
        if (loading != null && IsTarget(sceneRef)) loading.UpdateSceneProgress(progress);
    }
    protected override IEnumerator OnSceneLoaded(SceneRef sceneRef, Scene scene, NetworkLoadSceneParameters sceneParams)
    {
        yield return base.OnSceneLoaded(sceneRef, scene, sceneParams);
        if (loading != null && IsTarget(sceneRef)) loading.Complete();
    }
}
