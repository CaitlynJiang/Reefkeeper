using System;
using System.IO;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Reefkeeper;
public static class PreviewFertilizer
{
    public static string Main()
    {
        var station = UnityEngine.Object.FindFirstObjectByType<ReefFeedRefill>();
        var target = station.dispenser.transform.TransformPoint(new Vector3(0, .20f, 0));
        var go = new GameObject("Temporary feed preview");
        var camera = go.AddComponent<Camera>();
        camera.fieldOfView = 40; camera.nearClipPlane = .03f; camera.farClipPlane = 100;
        camera.transform.position = target + station.dispenser.transform.rotation * new Vector3(.16f, .35f, -.72f);
        camera.transform.LookAt(target);
        camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = new Color(.06f, .24f, .29f);
        camera.GetUniversalAdditionalCameraData().renderPostProcessing = false;
        var rt = RenderTexture.GetTemporary(1200, 900, 24); var old = RenderTexture.active;
        string path = Path.GetFullPath("../artifacts/fertilizer/station.png");
        try
        {
            RenderPipeline.SubmitRenderRequest(camera, new UniversalRenderPipeline.SingleCameraRequest { destination = rt });
            RenderTexture.active = rt;
            var image = new Texture2D(1200, 900, TextureFormat.RGB24, false); image.ReadPixels(new Rect(0, 0, 1200, 900), 0, 0); image.Apply();
            File.WriteAllBytes(path, image.EncodeToPNG()); UnityEngine.Object.DestroyImmediate(image);
            var nozzle = station.dispenser.nozzle;
            return path + " | nozzle direction=" + nozzle.forward + " at=" + nozzle.position + " root=" + station.dispenser.transform.position;
        }
        finally { RenderTexture.active = old; RenderTexture.ReleaseTemporary(rt); UnityEngine.Object.DestroyImmediate(go); }
    }
}
