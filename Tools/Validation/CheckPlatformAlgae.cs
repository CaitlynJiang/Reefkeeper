using System;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Reefkeeper;
using Reefkeeper.Corals;
using Object=UnityEngine.Object;
public static class CheckPlatformAlgae
{
 public static string Main()
 {
  if(Application.isPlaying)throw new InvalidOperationException("Edit mode only.");
  int checkedCount=0;
  foreach(var socket in Object.FindObjectsByType<RackSocket>(FindObjectsSortMode.None).Where(s=>s.kind==RackSocket.Kind.Table&&s.moss&&s.moss.surfaceKind==ReefSurfaceKind.Algae))
  {
   var clone=Object.Instantiate(socket.moss);clone.gameObject.hideFlags=HideFlags.HideAndDontSave;
   try
   {
    clone.transform.position=Vector3.one*1000;
    typeof(RackDirtPatch).GetMethod("Awake",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(clone,null);
    if(clone.growth.Length!=5)throw new Exception("Invalid leaf clump count");
    var scales=clone.growth.Select(t=>t.localScale).ToArray();
    clone.ApplyStroke(clone.requiredTravel*.5f,CleaningToolKind.Brush);
    if(Mathf.Abs(clone.Cleaned-.5f)>.001f)throw new Exception("Partial clean failed");
    clone.ApplyStroke(clone.requiredTravel,CleaningToolKind.Brush);
    if(!clone.Complete||clone.dirtVisual.enabled||clone.growth.Any(t=>t.gameObject.activeSelf))throw new Exception("Algae visible after clean");
    clone.ResetDirt();
    if(clone.Complete||!clone.dirtVisual.enabled||clone.growth.Any(t=>!t.gameObject.activeSelf))throw new Exception("Regrowth visibility failed");
    for(int i=0;i<scales.Length;i++)if((scales[i]-clone.growth[i].localScale).sqrMagnitude>.000001f)throw new Exception("Regrowth changed sizes");
    checkedCount++;
   }
   finally{Object.DestroyImmediate(clone.gameObject);}
  }
  EditorSceneManager.SaveScene(SceneManager.GetActiveScene());
  return "PASS "+checkedCount+" platform patches: partial clean, complete visual removal and regrowth restoring identical sizes/counts. Actual player progress untouched.";
 }
}
