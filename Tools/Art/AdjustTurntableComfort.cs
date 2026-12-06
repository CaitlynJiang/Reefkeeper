using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Reefkeeper.Corals;
using Reefkeeper.ShopTools;
public static class AdjustTurntableComfort
{
    static void Thicken(GameObject root)
    {
        foreach(var display in root.GetComponentsInChildren<VinylDisplay>(true))
        {
            var t=display.record.transform;
            float thickness=display.record.sharedMesh.bounds.size.z*Mathf.Abs(t.lossyScale.z);
            Undo.RecordObject(t,"Thicken records to 10mm");
            var scale=t.localScale;scale.z*=.010f/thickness;t.localScale=scale;
            PrefabUtility.RecordPrefabInstancePropertyModifications(t);
        }
    }
    public static string Main()
    {
        if(Application.isPlaying)throw new Exception("Edit mode required");
        var player=UnityEngine.Object.FindFirstObjectByType<VinylPlayer>(FindObjectsInactive.Include);
        Directory.CreateDirectory("../artifacts/turntable/comfort");
        string backup=Path.GetFullPath("../artifacts/turntable/comfort/before.unity");
        if(!File.Exists(backup))EditorSceneManager.SaveScene(player.gameObject.scene,backup,true);
        foreach(var t in player.turntableModel.GetComponentsInChildren<Transform>(true))Undo.RecordObject(t,"Separate turntable trim surfaces");
        CounterPropsBuilder.SpaceTurntableTrim(player.turntableModel.gameObject);
        Thicken(player.recordRack.gameObject);
        Undo.RecordObject(player,"Generous record magnet");player.snapRadius=.18f;player.snapHeight=.16f;
        foreach(string path in new[]{"Assets/Reefkeeper/Resources/Shop/RecordPlayer.prefab","Assets/Reefkeeper/Resources/Shop/StandRack.prefab"})
        {
            var prefab=PrefabUtility.LoadPrefabContents(path);
            try
            {
                if(path.Contains("RecordPlayer"))CounterPropsBuilder.SpaceTurntableTrim(prefab);else Thicken(prefab);
                PrefabUtility.SaveAsPrefabAsset(prefab,path);
            }
            finally{PrefabUtility.UnloadPrefabContents(prefab);}
        }
        EditorSceneManager.MarkSceneDirty(player.gameObject.scene);EditorSceneManager.SaveScene(player.gameObject.scene);
        return "Saved: front/back/side orange trim surfaces >=3mm outside body outline; records 10mm; snap radius18cm/height16cm. Prefabs and current scene updated.";
    }
}
