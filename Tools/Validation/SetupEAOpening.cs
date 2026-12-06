using UnityEngine;
using UnityEditor;
using UnityEditor.SceneManagement;
using Reefkeeper;
public static class SetupEAOpening
{
    public static string Main()
    {
        if(Application.isPlaying)throw new System.Exception("Stop Play first");
        const string path="Assets/Reefkeeper/Generated/SurfaceIntro/EA_WelcomeSky.mat";
        var sky=AssetDatabase.LoadAssetAtPath<Material>(path);
        if(!sky)
        {
            sky=new Material(Shader.Find("Reefkeeper/Surface Sky")){name="EA Welcome Sky"};
            sky.SetTexture("_MainTex",Texture2D.grayTexture);sky.SetFloat("_Blend",1);sky.SetFloat("_Stars",0);sky.SetFloat("_Glow",.15f);
            sky.SetColor("_Zenith",new Color(.035f,.12f,.20f));sky.SetColor("_Horizon",new Color(.13f,.30f,.34f));
            sky.SetColor("_Cloud",new Color(.13f,.30f,.34f));sky.SetColor("_Disc",new Color(.18f,.38f,.40f));
            AssetDatabase.CreateAsset(sky,path);
        }
        var opening=Object.FindFirstObjectByType<OpeningDiveSequence>();Undo.RecordObject(opening,"Enable EA welcome");
        opening.earlyAccessOpening=true;opening.earlyAccessSky=sky;opening.showSwimLesson=false;
        opening.earlyAccessTitleFont=AssetDatabase.LoadAssetAtPath<Font>("Assets/Reefkeeper/Fonts/Orbitron,Pacifico/Pacifico/Pacifico-Regular.ttf");
        if(!opening.earlyAccessTitleFont)throw new System.Exception("Pacifico font missing");
        EditorUtility.SetDirty(opening);PrefabUtility.RecordPrefabInstancePropertyModifications(opening);
        EditorSceneManager.MarkSceneDirty(opening.gameObject.scene);EditorSceneManager.SaveScene(opening.gameObject.scene);
        return "EA welcome enabled: existing sky shader, one autosave slot, no Lucky image until supplied.";
    }
}
