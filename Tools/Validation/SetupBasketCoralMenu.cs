using UnityEngine;
using UnityEditor;
using UnityEditor.SceneManagement;
using Reefkeeper;
public static class SetupBasketCoralMenu
{
    public static string Main()
    {
        if(Application.isPlaying)throw new System.Exception("Stop Play before authoring");
        int count=0;
        foreach(var lid in Object.FindObjectsByType<ReefScooterBasketLid>(FindObjectsInactive.Include,FindObjectsSortMode.None))
        {
            Undo.RecordObject(lid.transform,"Reverse basket opening side");
            lid.transform.localRotation=Quaternion.Euler(0,180,0);
            var menu=lid.GetComponent<ReefBasketCoralMenu>();if(!menu)menu=Undo.AddComponent<ReefBasketCoralMenu>(lid.gameObject);
            menu.lid=lid;EditorUtility.SetDirty(menu);
            PrefabUtility.RecordPrefabInstancePropertyModifications(lid.transform);
            PrefabUtility.RecordPrefabInstancePropertyModifications(menu);
            EditorSceneManager.MarkSceneDirty(lid.gameObject.scene);count++;
        }
        EditorSceneManager.SaveScene(EditorSceneManager.GetActiveScene());
        return "Reversed and wired "+count+" basket(s).";
    }
}
