using System;
using System.Linq;
using System.Text;
using UnityEngine;
using Reefkeeper.Corals;
public static class MeasureTurntableSurfaces
{
    public static string Main()
    {
        var root = UnityEngine.Object.FindFirstObjectByType<VinylPlayer>(FindObjectsInactive.Include).turntableModel;
        var sb = new StringBuilder();
        foreach (var f in root.GetComponentsInChildren<MeshFilter>(true).Where(f=>f.name=="Tt_Body" || f.name.Contains("Stripe")))
        {
            var mesh=f.sharedMesh; var v=mesh.vertices; var m=root.worldToLocalMatrix*f.transform.localToWorldMatrix;
            sb.AppendLine(f.name);
            for(int s=0;s<mesh.subMeshCount;s++)
            {
                var tris=mesh.GetTriangles(s); var points=tris.Select(i=>m.MultiplyPoint3x4(v[i])).ToArray();
                sb.AppendLine($"  submesh{s} tris={tris.Length/3} x=[{points.Min(p=>p.x):F7},{points.Max(p=>p.x):F7}] z=[{points.Min(p=>p.z):F7},{points.Max(p=>p.z):F7}]");
                var planes=new System.Collections.Generic.List<string>();
                for(int i=0;i<tris.Length;i+=3)
                {
                    var a=m.MultiplyPoint3x4(v[tris[i]]);var b=m.MultiplyPoint3x4(v[tris[i+1]]);var c=m.MultiplyPoint3x4(v[tris[i+2]]);
                    var n=Vector3.Cross(b-a,c-a).normalized;
                    if(Mathf.Abs(n.z)>.999f)planes.Add($"z={a.z:F7} normal={n.z:F0}");
                }
                sb.AppendLine("    front/back planes: "+string.Join("; ",planes.Distinct()));
            }
        }
        return sb.ToString();
    }
}
