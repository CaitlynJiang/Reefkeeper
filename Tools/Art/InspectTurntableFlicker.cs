using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;
using Reefkeeper.Corals;
public static class InspectTurntableFlicker
{
    public static string Main()
    {
        var player = Object.FindFirstObjectByType<VinylPlayer>(FindObjectsInactive.Include);
        var root = player.turntableModel; var sb = new StringBuilder();
        sb.AppendLine($"root={root.name} position={root.position} scale={root.lossyScale} near={Camera.main.nearClipPlane} far={Camera.main.farClipPlane}");
        foreach (var filter in root.GetComponentsInChildren<MeshFilter>(true))
        {
            var mesh = filter.sharedMesh; var r = filter.GetComponent<MeshRenderer>();
            var matrix = root.worldToLocalMatrix * filter.transform.localToWorldMatrix;
            var b = mesh.bounds; var bounds = new Bounds(matrix.MultiplyPoint3x4(b.center), Vector3.zero);
            for(int i=0;i<8;i++) bounds.Encapsulate(matrix.MultiplyPoint3x4(b.center+Vector3.Scale(b.extents,new Vector3((i&1)==0?-1:1,(i&2)==0?-1:1,(i&4)==0?-1:1))));
            sb.AppendLine(filter.name + " active=" + filter.gameObject.activeInHierarchy + " bounds=" + bounds.ToString("F6") + " mesh=" + AssetDatabase.GetAssetPath(mesh));
            foreach(var mat in r.sharedMaterials) sb.AppendLine($"  {mat.name} shader={mat.shader.name} queue={mat.renderQueue} path={AssetDatabase.GetAssetPath(mat)}");
        }
        return sb.ToString();
    }
}
