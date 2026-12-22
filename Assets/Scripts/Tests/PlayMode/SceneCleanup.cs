using System.Collections;
using UnityEngine.SceneManagement;

namespace SolarMajesty.Tests
{
    /// <summary>For play tests that load the game scene: leave no running game behind for the next fixture.</summary>
    internal static class SceneCleanup
    {
        private const string GameScene = "LunarOutpost_Sandbox";

        public static IEnumerator UnloadGame()
        {
            Scene game = SceneManager.GetSceneByName(GameScene);
            if (!game.isLoaded) yield break;
            // Unity will not unload the last scene, so an empty one takes its place.
            SceneManager.SetActiveScene(SceneManager.CreateScene("AfterTest-" + System.Guid.NewGuid().ToString("N")));
            yield return SceneManager.UnloadSceneAsync(game);
        }
    }
}
