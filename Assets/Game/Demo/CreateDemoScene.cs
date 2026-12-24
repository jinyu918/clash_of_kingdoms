using UnityEditor;
using UnityEditor.SceneManagement;

public static class CreateDemoScene
{
    [MenuItem("Clash of Kingdoms/Create Demo Scene")]
    public static void Create()
    {
        var scene = EditorSceneManager.OpenScene("Assets/Scenes/Main.unity", OpenSceneMode.Single);
        EditorSceneManager.SaveScene(scene, "Assets/Scenes/Main.unity");
    }
}
