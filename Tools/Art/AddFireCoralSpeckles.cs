// Bake soft orange polyp markings into the existing cream-to-gold gradient.
// Uses the existing Lit material and UVs; no extra render passes or runtime code.
using System;
using System.IO;
using UnityEngine;
using UnityEditor;
public static class AddFireCoralSpeckles
{
 const string Folder="Assets/Reefkeeper/Textures/FireCoral";
 struct Spot {public float x,y,rx,ry,strength;}
 public static string Main()
 {return Bake(false);}
 public static string Refine(){return Bake(true);}
 static string Bake(bool refine)
 {
  if(Application.isPlaying)throw new Exception("Edit mode required");
  string path=Folder+"/CreamOrangeSpeckles.png";
  if(File.Exists(path)&&!refine)throw new Exception("Texture already exists; preserve artist changes.");
  Directory.CreateDirectory(Folder);Directory.CreateDirectory("../artifacts/fire-coral");
  if(!File.Exists("../artifacts/fire-coral/FireCoralAmber.before.mat"))File.Copy("Assets/Reefkeeper/Generated/V3/FireCoralAmber.mat","../artifacts/fire-coral/FireCoralAmber.before.mat",false);
  const int width=256,height=1024,columns=8,rows=32;var rng=new System.Random(2911297);var spots=new Spot[columns*rows];
  for(int y=0;y<rows;y++)for(int x=0;x<columns;x++)spots[y*columns+x]=new Spot{x=(x+.2f+(float)rng.NextDouble()*.6f)/columns,y=(y+.2f+(float)rng.NextDouble()*.6f)/rows,rx=(.21f+(float)rng.NextDouble()*.11f)/columns,ry=(.20f+(float)rng.NextDouble()*.10f)/rows,strength=.68f+(float)rng.NextDouble()*.18f};
  var pixels=new Color[width*height];
  for(int y=0;y<height;y++)for(int x=0;x<width;x++)
  {
   float u=(x+.5f)/width,v=(y+.5f)/height;var color=Color.Lerp(new Color(1,.76f,.38f),new Color(1,.95f,.74f),Mathf.SmoothStep(0,1,v));
   int cx=Mathf.FloorToInt(u*columns),cy=Mathf.FloorToInt(v*rows);float amount=0;
   for(int dy=-1;dy<=1;dy++)for(int dx=-1;dx<=1;dx++)
   {int sy=cy+dy;if(sy<0||sy>=rows)continue;var s=spots[sy*columns+(cx+dx+columns)%columns];float distX=Mathf.Abs(u-s.x);distX=Mathf.Min(distX,1-distX);float distY=v-s.y;float d=Mathf.Sqrt(distX*distX/(s.rx*s.rx)+distY*distY/(s.ry*s.ry));amount=Mathf.Max(amount,(1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(.45f,1,d)))*s.strength);}
   // White/cream tips remain readable; markings soften near the very end.
   amount*=1-.45f*Mathf.SmoothStep(0,1,Mathf.InverseLerp(.91f,1,v));pixels[y*width+x]=Color.Lerp(color,new Color(.97f,.35f,.075f),amount);
  }
  var texture=new Texture2D(width,height,TextureFormat.RGBA32,false);texture.SetPixels(pixels);texture.Apply();File.WriteAllBytes(path,texture.EncodeToPNG());UnityEngine.Object.DestroyImmediate(texture);
  AssetDatabase.ImportAsset(path);var importer=(TextureImporter)AssetImporter.GetAtPath(path);importer.textureType=TextureImporterType.Default;importer.sRGBTexture=true;importer.mipmapEnabled=true;importer.alphaSource=TextureImporterAlphaSource.None;importer.wrapModeU=TextureWrapMode.Repeat;importer.wrapModeV=TextureWrapMode.Clamp;importer.filterMode=FilterMode.Trilinear;importer.anisoLevel=2;importer.maxTextureSize=1024;importer.textureCompression=TextureImporterCompression.Compressed;
  var android=importer.GetPlatformTextureSettings("Android");android.overridden=true;android.maxTextureSize=1024;android.format=TextureImporterFormat.ASTC_6x6;importer.SetPlatformTextureSettings(android);importer.SaveAndReimport();
  var mat=AssetDatabase.LoadAssetAtPath<Material>("Assets/Reefkeeper/Generated/V3/FireCoralAmber.mat");var asset=AssetDatabase.LoadAssetAtPath<Texture2D>(path);Undo.RecordObject(mat,"Add subtle orange coral markings");mat.SetTexture("_BaseMap",asset);mat.SetTexture("_MainTex",asset);EditorUtility.SetDirty(mat);AssetDatabase.SaveAssets();
  return "Added 256x1024 soft orange speckles over the existing cream-gold gradient. Mipmaps + Android ASTC 6x6. Existing branch geometry, shader and cleaning unchanged.";
 }
}
