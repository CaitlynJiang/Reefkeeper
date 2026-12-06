using System.Linq;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEditor;
using Reefkeeper;
public static class InspectFeedTransforms
{
    public static string Main()
    {
        var station = Object.FindFirstObjectByType<ReefFeedRefill>(FindObjectsInactive.Include);
        var scene = SceneManager.GetActiveScene();
        string Row(Transform t) => t.name + " | parent=" + t.parent?.name + " | position=" + t.position.ToString("F4") + " local=" + t.localPosition.ToString("F4") + " | rotation=" + t.eulerAngles.ToString("F4") + " local=" + t.localEulerAngles.ToString("F4") + " | scale=" + t.localScale.ToString("F4");
        return scene.path + " dirty=" + scene.isDirty + " play=" + Application.isPlaying + "\n" +
            string.Join("\n", station.GetComponentsInChildren<Transform>(true).Select(Row)) +
            "\nANCESTORS\n" + (station.transform.parent ? Row(station.transform.parent) : "none (top-level)") +
            "\nSELECTED\n" + string.Join("\n", Selection.transforms.Select(Row)) +
            "\nHANDLE " + Tools.pivotRotation + " " + Tools.pivotMode;
    }
}
