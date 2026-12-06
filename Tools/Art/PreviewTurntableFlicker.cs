using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Reefkeeper.Corals;
public static class PreviewTurntableFlicker
{
    public static string Main()
    {
        var root=Object.FindFirstObjectByType<VinylPlayer>(FindObjectsInactive.Include).turntableModel;
        string folder=Path.GetFullPath("../artifacts/turntable/flicker");Directory.CreateDirectory(folder);
        var go=new GameObject("Temporary turntable inspection camera");var camera=go.AddComponent<Camera>();
        camera.fieldOfView=36;camera.nearClipPlane=.06f;camera.farClipPlane=1500;
        camera.GetUniversalAdditionalCameraData().renderPostProcessing=false;
        var rt=RenderTexture.GetTemporary(1000,700,24);var old=RenderTexture.active;
        try
        {
            float[] angles={-55f,0f,55f};
            for(int i=0;i<angles.Length;i++)
            {
                var target=root.TransformPoint(new Vector3(0,.09f,.10f));
                var offset=Quaternion.Euler(0,angles[i],0)*new Vector3(0,.21f,.85f);
                camera.transform.position=target+root.rotation*offset;
                camera.transform.LookAt(target,root.up);
                RenderPipeline.SubmitRenderRequest(camera,new UniversalRenderPipeline.SingleCameraRequest{destination=rt});
                RenderTexture.active=rt;var texture=new Texture2D(1000,700,TextureFormat.RGB24,false);
                texture.ReadPixels(new Rect(0,0,1000,700),0,0);texture.Apply();
                File.WriteAllBytes(Path.Combine(folder,"front-"+i+".png"),texture.EncodeToPNG());Object.DestroyImmediate(texture);
            }
            return folder;
        }
        finally{RenderTexture.active=old;RenderTexture.ReleaseTemporary(rt);Object.DestroyImmediate(go);}
    }
}
