using UnityEngine;

namespace Reefkeeper
{
    // Shipwreck.fbx merges planks, masts, ribs, hull and props into one MeshCollider.
    // Test a confirmed mesh hit against the three plank surfaces from Blender/shipwreck.py.
    internal static class ShipwreckDeckPlanks
    {
        static readonly Matrix4x4 Bow = IntoBuilderFrame(2.16f, new Vector3(.35f, -.15f, 1), -6, 17, -4);
        static readonly Matrix4x4 Stern = IntoBuilderFrame(-2.664f, new Vector3(-.2f, .85f, .95f), 28, -13, 5);

        static Matrix4x4 IntoBuilderFrame(float pivotX, Vector3 offset, float z, float x, float y)
        {
            var pivot = Vector3.right * pivotX;
            var rotation = Quaternion.AngleAxis(z, Vector3.forward) * Quaternion.AngleAxis(x, Vector3.right)
                * Quaternion.AngleAxis(y, Vector3.up);
            return (Matrix4x4.TRS(pivot + offset, rotation, Vector3.one) * Matrix4x4.Translate(-pivot)).inverse;
        }

        public static bool Contains(Vector3 meshPoint, Vector3 meshNormal)
        {
            // The Blender model is Z-up. The importer exchanges its Y and Z axes.
            var point = new Vector3(meshPoint.x, meshPoint.z, meshPoint.y);
            var normal = new Vector3(meshNormal.x, meshNormal.z, meshNormal.y);
            if (Bow.MultiplyVector(normal).z > .78f && OnPlanks(Bow.MultiplyPoint3x4(point), .62f, .97f, -.04f)) return true;
            if (Stern.MultiplyVector(normal).z <= .78f) return false;
            var sternPoint = Stern.MultiplyPoint3x4(point);
            return OnPlanks(sternPoint, .02f, .25f, -.0425f) || OnPlanks(sternPoint, 0, .20f, .7775f);
        }

        static bool OnPlanks(Vector3 p, float start, float end, float floorOffset)
        {
            float u = p.x / 7.2f + .5f;
            if (u < start - .025f || u > end + .025f) return false; // Ragged plank ends.
            float width = 1.2f * Mathf.Pow(Mathf.Max(0, Mathf.Sin(Mathf.PI * (.16f + .84f * u))), .55f);
            if (Mathf.Abs(p.y) > .95f * width) return false;
            float t = 2 * u - 1;
            float height = .34f * t * t + .05f * u + floorOffset;
            return Mathf.Abs(p.z - height) <= .035f;
        }
    }
}
