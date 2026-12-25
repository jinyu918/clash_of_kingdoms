using System;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using ClashOfKingdoms.Demo;

public static class CreateDemoScene
{
    private const string ScenePath = "Assets/Scenes/Main.unity";

    [MenuItem("Clash of Kingdoms/Open Game")]
    public static void Open()
    {
        if (EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
    }

    [MenuItem("Clash of Kingdoms/Build Windows")]
    public static void BuildWindows()
    {
        var data = Resources.Load<GameRules>("GameRules");
        if (data == null) throw new InvalidOperationException("Missing GameRules");
        data.Load();
        var report = BuildPipeline.BuildPlayer(new[] { ScenePath },
            "Builds/Windows-x64/CrownMarch.exe", BuildTarget.StandaloneWindows64, BuildOptions.None);
        if (report.summary.result != BuildResult.Succeeded)
            throw new InvalidOperationException("Windows build failed: " + report.summary.result);
        Debug.Log("Built player: " + report.summary.outputPath);
    }
}
