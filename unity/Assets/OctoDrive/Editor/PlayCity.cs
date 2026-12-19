// Pressing Play always starts the OctoDrive city, whatever scene is open in the editor.
using UnityEditor;
using UnityEditor.SceneManagement;

namespace OctoDrive.EditorTools
{
    [InitializeOnLoad]
    static class PlayCity
    {
        static PlayCity()
        {
            EditorApplication.delayCall += () =>
            {
                var scene = AssetDatabase.LoadAssetAtPath<SceneAsset>(Setup.ScenePath);
                if (scene != null) EditorSceneManager.playModeStartScene = scene;
            };
        }
    }
}
