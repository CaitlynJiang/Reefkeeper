using System.IO;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Reefkeeper;
public static class PreviewFeedHandle
{
    public static string Main()
    {
        var feed = Object.FindFirstObjectByType<ReefFeedDispenser>();
        var go = new GameObject("Temporary handle preview"); var camera = go.AddComponent<Camera>();
        var marker = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        marker.name = "Temporary handle anchor marker"; marker.transform.position = feed.attachTransform.position;
        marker.transform.localScale = Vector3.one * .012f;
        var material = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
        material.SetColor("_BaseColor", Color.cyan); marker.GetComponent<Renderer>().sharedMaterial = material;
        camera.fieldOfView = 36; camera.nearClipPlane = .02f; camera.farClipPlane = 100;
        var target = feed.transform.TransformPoint(new Vector3(0, .22f, 0));
        camera.transform.position = target + feed.transform.rotation * new Vector3(.16f, .20f, -.7f);
        camera.transform.LookAt(target); camera.GetUniversalAdditionalCameraData().renderPostProcessing = false;
        var rt = RenderTexture.GetTemporary(900, 900, 24); var old = RenderTexture.active;
        var path = Path.GetFullPath("../artifacts/fertilizer/handle-grip/preview.png");
        try
        {
            RenderPipeline.SubmitRenderRequest(camera, new UniversalRenderPipeline.SingleCameraRequest { destination = rt });
            RenderTexture.active = rt;
            var image = new Texture2D(900, 900, TextureFormat.RGB24, false);
            image.ReadPixels(new Rect(0, 0, 900, 900), 0, 0); image.Apply();
            File.WriteAllBytes(path, image.EncodeToPNG()); Object.DestroyImmediate(image);
            return path;
        }
        finally
        {
            RenderTexture.active = old; RenderTexture.ReleaseTemporary(rt);
            Object.DestroyImmediate(marker); Object.DestroyImmediate(material); Object.DestroyImmediate(go);
        }
    }
}
