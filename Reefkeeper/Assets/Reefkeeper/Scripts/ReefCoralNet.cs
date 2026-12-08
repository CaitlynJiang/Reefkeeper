using System.Collections.Generic;
using Reefkeeper.Corals;
using UnityEngine;

namespace Reefkeeper
{
    [DefaultExecutionOrder(1160)]
    public sealed class ReefCoralNet : MonoBehaviour
    {
        public ReefCargoDock dock;
        public Transform hook;
        public Material material;
        [Min(.001f)] public float cordRadius = .0045f;
        const int Knots = 8;
        GameObject visual;
        Mesh mesh;
        Object previous;
        CoralGrowth growth;
        int lastStage = -1;
        public bool IsVisible => visual && visual.activeSelf;

        void LateUpdate()
        {
            // Seeds and mature capsules share the sling; fertilizer hangs on the bare hook.
            var item = dock && (dock.Occupant is ReefCoralFragment || dock.Occupant is ReefCoralCapsule) ? dock.Occupant : null;
            if (!item)
            {
                if (IsVisible) visual.SetActive(false);
                previous = null;
                return;
            }
            if (item != previous) growth = item is ReefCoralFragment ? item.GetComponent<CoralGrowth>() : null;
            int stage = growth ? growth.stage : 0;
            if (item == previous && stage == lastStage) return;
            previous = item;
            lastStage = stage;
            Build(growth && growth.Current ? growth.Current : item.transform);
        }

        void Build(Transform coral)
        {
            if (!visual)
            {
                visual = new GameObject("Coral net mesh");
                visual.transform.SetParent(transform, false);
                mesh = new Mesh { name = "Hanging coral net" };
                visual.AddComponent<MeshFilter>().sharedMesh = mesh;
                visual.AddComponent<MeshRenderer>().sharedMaterial = material;
            }

            // Measure in dock space. Using the rotated world AABB would inflate the bag
            // on every diagonal scooter and measuring inactive stages would fit the wrong coral.
            Bounds bounds = default;
            bool measured = false;
            void Measure(Vector3 point)
            {
                if (!measured) bounds = new Bounds(point,Vector3.zero);
                else bounds.Encapsulate(point);
                measured = true;
            }
            var scratch = new List<Vector3>();
            foreach (var filter in coral.GetComponentsInChildren<MeshFilter>())
            {
                var source = filter.sharedMesh;
                var renderer = filter.GetComponent<MeshRenderer>();
                if (!source || !renderer || !renderer.enabled || filter.name == "Pickup outline") continue;
                var matrix = transform.worldToLocalMatrix * filter.transform.localToWorldMatrix;
                if (source.isReadable)
                {
                    source.GetVertices(scratch);
                    foreach (var vertex in scratch) Measure(matrix.MultiplyPoint3x4(vertex));
                }
                else
                {
                    Bounds b = source.bounds;
                    for (int i = 0; i < 8; i++)
                    {
                        var sign = new Vector3((i&1)==0?-1:1,(i&2)==0?-1:1,(i&4)==0?-1:1);
                        Measure(matrix.MultiplyPoint3x4(b.center + Vector3.Scale(sign,b.extents)));
                    }
                }
            }
            if (!measured) { visual.SetActive(false); return; }

            var vertices = new List<Vector3>();
            var indices = new List<int>();
            var rings = new Vector3[5,Knots];
            float radius = Mathf.Max(cordRadius, bounds.size.magnitude * .009f);
            float clearance = radius * 2 + bounds.extents.magnitude * .035f;
            float foot = bounds.min.y - radius * 2;
            float height = bounds.size.y;
            // Stagger knots on a rounded pouch. A slight allowance keeps chords between
            // knots clear of the coral, even on the shorter diagonal across a diamond.
            Vector3 Surface(float angle)
            {
                float rx = bounds.extents.x * 1.04f + clearance;
                float rz = bounds.extents.z * 1.04f + clearance;
                return new Vector3(rx * Mathf.Cos(angle), 0, rz * Mathf.Sin(angle));
            }
            void Cord(Vector3 start, Vector3 end, float thickness)
            {
                var axis = (end-start).normalized;
                var u = Vector3.Cross(axis,Mathf.Abs(axis.y)>.9f?Vector3.right:Vector3.up).normalized;
                var v = Vector3.Cross(axis,u);
                int first = vertices.Count;
                for (int i=0;i<5;i++)
                {
                    float t = i*Mathf.PI*2/5;
                    var offset = thickness*(u*Mathf.Cos(t)+v*Mathf.Sin(t));
                    vertices.Add(start+offset);
                    vertices.Add(end+offset);
                }
                for(int i=0;i<5;i++)
                {
                    int a=first+2*i,b=first+2*((i+1)%5);
                    indices.AddRange(new[]{a,b,a+1,b,b+1,a+1});
                }
            }
            var levels = new[]{foot-radius*2, foot+height*.035f,foot+height*.29f,foot+height*.55f,foot+height*.80f};
            var fullness = new[]{.48f,.92f,1.03f,1.02f,.98f};
            for(int j=0;j<Knots;j++)
            {
                var straight = Surface(j*Mathf.PI*2/Knots);
                var offset = Surface((j+.5f)*Mathf.PI*2/Knots);
                for(int row=0;row<levels.Length;row++)
                {
                    var delta = row%2==0 ? straight : offset;
                    delta *= fullness[row];
                    rings[row,j]=new Vector3(bounds.center.x,levels[row],bounds.center.z)+delta;
                }
            }
            for(int j=0;j<Knots;j++)
            {
                Cord(new Vector3(bounds.center.x,levels[0],bounds.center.z),rings[0,j],radius);
                for(int row=0;row<4;row++)
                {
                    int neighbor=(j+(row%2==0?-1:1)+Knots)%Knots;
                    Cord(rings[row,j],rings[row+1,j],radius);
                    Cord(rings[row,j],rings[row+1,neighbor],radius);
                }
                Cord(rings[4,j],rings[4,(j+1)%Knots],radius*1.1f);
                if(hook && j%2==0)
                {
                    var rim = rings[4,j];
                    var end = transform.InverseTransformPoint(hook.position);
                    var shoulder = rim;
                    shoulder.y = Mathf.Min(end.y, bounds.max.y + clearance);
                    // Ease over the crown in a continuous handle instead of a square bend.
                    var last = rim;
                    for (int k=1;k<=6;k++)
                    {
                        float t=k/6f;
                        var next=Vector3.Lerp(Vector3.Lerp(rim,shoulder,t),Vector3.Lerp(shoulder,end,t),t);
                        Cord(last,next,radius*1.1f);
                        last=next;
                    }
                }
            }
            mesh.Clear();
            mesh.SetVertices(vertices);
            mesh.SetTriangles(indices,0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            visual.SetActive(true);
        }

        void OnDestroy() { if(mesh) Destroy(mesh); }
    }
}
