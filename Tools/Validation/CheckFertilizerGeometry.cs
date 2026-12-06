using System;
using System.Linq;
using UnityEngine;
using Reefkeeper;
public static class CheckFertilizerGeometry
{
    public static string Main()
    {
        var feed = UnityEngine.Object.FindFirstObjectByType<ReefFeedDispenser>(FindObjectsInactive.Include);
        var collider = feed.GetComponent<BoxCollider>();
        var localBounds = new Bounds(collider.center, collider.size + Vector3.one * .001f);
        foreach (var mesh in feed.visual.GetComponentsInChildren<MeshFilter>(true))
            foreach (var vertex in mesh.sharedMesh.vertices)
                if (!localBounds.Contains(feed.transform.InverseTransformPoint(mesh.transform.TransformPoint(vertex))))
                    throw new Exception("Visible box escapes its grab collider: " + mesh.name);
        var body = feed.visual.GetComponentsInChildren<MeshFilter>(true).Single(m=>m.name=="Feed_Box_Tilt_Static");
        var grip = feed.transform.InverseTransformPoint(feed.attachTransform.position);
        if (grip.y < localBounds.max.y * .85f || body.sharedMesh.vertices.Min(v =>
                Vector3.Distance(body.transform.TransformPoint(v), feed.attachTransform.position)) > .012f)
            throw new Exception("Grip is not on the upper handle.");
        if (Vector3.Distance(feed.transform.localScale, Vector3.one * .6f) > .001f)
            throw new Exception("Box is not at 60 percent scale.");
        var frame = feed.refill.seat.parent;
        if (!frame || frame.name != "ReplenishFrame") throw new Exception("Refill seat must follow the visible frame.");
        if (Vector3.Distance(feed.refill.seat.position, frame.position) > .02f)
            throw new Exception("Refill target is separated from the visible frame.");
        return "PASS: 60-percent box and handle fully covered by grab collider; grip on upper handle; refill target attached to visible frame.";
    }
}
