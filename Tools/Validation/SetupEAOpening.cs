using UnityEngine;
using UnityEditor;
using UnityEditor.SceneManagement;
using Reefkeeper;
public static class SetupEAOpening
{
    public static string Main()
    {
        if(Application.isPlaying)throw new System.Exception("Stop Play first");
        var sky=AssetDatabase.LoadAssetAtPath<Material>("Assets/Reefkeeper/Generated/SurfaceIntro/EA_WelcomeSky.mat");
        if(!sky)throw new System.Exception("Welcome skybox missing");
        var opening=Object.FindFirstObjectByType<OpeningDiveSequence>();Undo.RecordObject(opening,"Enable EA welcome");
        opening.earlyAccessOpening=true;opening.earlyAccessSky=sky;opening.showSwimLesson=true;
        opening.earlyAccessTitleFont=AssetDatabase.LoadAssetAtPath<Font>("Assets/Reefkeeper/Fonts/Orbitron,Pacifico/Pacifico/Pacifico-Regular.ttf");
        if(!opening.earlyAccessTitleFont)throw new System.Exception("Pacifico font missing");
        EditorUtility.SetDirty(opening);PrefabUtility.RecordPrefabInstancePropertyModifications(opening);
        EditorSceneManager.MarkSceneDirty(opening.gameObject.scene);EditorSceneManager.SaveScene(opening.gameObject.scene);
        return "EA welcome enabled with the reef skybox.";
    }
}
