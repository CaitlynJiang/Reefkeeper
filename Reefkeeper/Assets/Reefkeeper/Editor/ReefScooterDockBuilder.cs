using System;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Reefkeeper.Editor
{
    public static class ReefScooterDockBuilder
    {
        public static string Build()
        {
            if (Application.isPlaying) throw new InvalidOperationException("Stop Play mode before authoring docks.");
            AddToPrefab("Assets/Reefkeeper/Generated/ScooterPrototype/ScooterPrototype.prefab", false);
            AddToPrefab("Assets/Reefkeeper/Generated/TwinScooter/TwinScooter.prefab", true);
            AssetDatabase.SaveAssets();
            return "Added two editable tool docks to each scooter; 144 extra triangles total.";
        }

        static void AddToPrefab(string path, bool twin)
        {
            var root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                var yellow = AssetDatabase.LoadAssetAtPath<Material>("Assets/Reefkeeper/Generated/TwinScooter/Safety yellow.mat");
                var gray = AssetDatabase.LoadAssetAtPath<Material>("Assets/Reefkeeper/Generated/TwinScooter/Grip gray.mat");
                if (!yellow || !gray) throw new InvalidOperationException("Scooter materials missing.");
                for (int side = -1; side <= 1; side += 2)
                {
                    string name = side < 0 ? "Tool dock left" : "Tool dock right";
                    if (root.transform.Find(name)) continue;
                    var dock = new GameObject(name).transform;
                    dock.SetParent(root.transform, false);
                    dock.localPosition = twin ? new Vector3(side * .30f, .105f, -.025f) : new Vector3(side * .14f, .16f, .055f);
                    dock.gameObject.AddComponent<ReefToolDock>();
                    Cube(dock, "Gray pad", new Vector3(0, -.032f, 0), new Vector3(.08f, .012f, .07f), gray);
                    Cube(dock, "Yellow clip left", new Vector3(-.035f, -.004f, 0), new Vector3(.012f, .045f, .055f), yellow);
                    Cube(dock, "Yellow clip right", new Vector3(.035f, -.004f, 0), new Vector3(.012f, .045f, .055f), yellow);
                }
                PrefabUtility.SaveAsPrefabAsset(root, path);
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }

        static void Cube(Transform parent, string name, Vector3 at, Vector3 size, Material material)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            UnityEngine.Object.DestroyImmediate(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false); go.transform.localPosition = at; go.transform.localScale = size;
            var renderer = go.GetComponent<MeshRenderer>(); renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
        }
    }
}
