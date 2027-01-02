// Cooperative adapter for Zmarfan/SilksongWardrobe, commit 9878da6abffbbbae13fdabb76c66fe1c81d4f89b.
// Reuses the upstream dress masks, compute shader, HSL conversion and layer composition.
// Deliberately has no shared-material replacement, sprite scanning, or network publishing.
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using BepInEx;
using SilksongWardrobe.Extensions;
using UnityEngine;

namespace LoomCoop.Wardrobe;

[BepInPlugin(Id,"SilksongWardrobe Coop Adapter", "0.4.5")]
public sealed class CoopWardrobe : BaseUnityPlugin
{
    public const string Id="local.loomcoop.wardrobe";
    public static CoopWardrobe Instance=null!;
    private readonly Dictionary<string,Texture2D> blue=new(StringComparer.Ordinal);
    private bool started;
    public bool Loading { get; private set; }
    public string Error { get; private set; }="";
    public int LoadedCount=>blue.Count;
    private void Awake(){Instance=this;Logger.LogInfo("Wardrobe per-renderer service ready; shared game textures unchanged");}
    public void Warm()
    {
        if(started)return;
        started=true;Loading=true;StartCoroutine(LoadBlue());
    }
    public Texture? Resolve(string collection,Texture original)
    {
        if(collection!="Knight" || original==null)return null;
        if(!blue.TryGetValue(original.name,out var result) || result.width!=original.width || result.height!=original.height)return null;
        if(result.filterMode!=original.filterMode)result.filterMode=original.filterMode;
        if(result.wrapMode!=original.wrapMode)result.wrapMode=original.wrapMode;
        return result;
    }
    private IEnumerator LoadBlue()
    {
        AssetBundle? bundle=null;
        try
        {
            var root=Path.Combine(Path.GetDirectoryName(GetType().Assembly.Location)!,"assets");
            var shader=OpenShader(root,out bundle);
            if(shader==null)yield break;
            // Menu-time preparation only; textures are shared locally by every default avatar.
            for(int index=0;index<4;index++)
            {
                yield return null;
                string name="atlas"+index;
                var texture=Compose(Path.Combine(root,"MaterialTextures","Knight",name),shader);
                texture.name="LoomCoopBlueDress_"+name;blue.Add(name,texture);
            }
            Logger.LogInfo("WARDROBE prepared four blue dress atlases; no original material or skin identity modified");
        }
        finally
        {
            if(bundle!=null)bundle.Unload(true);
            Loading=false;
        }
    }
    private ComputeShader? OpenShader(string root,out AssetBundle? bundle)
    {
        bundle=null;
        try
        {
            if(!SystemInfo.supportsComputeShaders)throw new InvalidOperationException("This graphics device does not support Wardrobe's compute shader");
            bundle=AssetBundle.LoadFromFile(Path.Combine(root,"shaders"));
            if(bundle==null)throw new IOException("Wardrobe shader bundle missing or incompatible");
            return bundle.LoadAsset<ComputeShader>("Assets/Shaders/TextureShader.compute")??throw new IOException("Wardrobe texture compute shader missing");
        }
        catch(Exception error){Error=error.Message;Logger.LogError(error);return null;}
    }
    // Unity coroutine exceptions are logged by the engine; report a stable UI status as well.
    private Texture2D Compose(string directory,ComputeShader shader)
    {
        Texture2D? top=null,bottom=null,output=null;RenderTexture? result=null;
        var previous=RenderTexture.active;
        try
        {
            top=ReadLayer(Path.Combine(directory,"0.png"));bottom=ReadLayer(Path.Combine(directory,"1.png"));
            if(top.width!=bottom.width || top.height!=bottom.height)throw new IOException("Wardrobe layer size mismatch");
            result=new RenderTexture(top.width,top.height,0,RenderTextureFormat.ARGB32){enableRandomWrite=true};
            if(!result.Create())throw new IOException("Wardrobe render texture allocation failed");
            int kernel=shader.FindKernel("CSMain");
            new Color(121/255f,64/255f,74/255f).HueSaturationStepsToColor(new Color(65/255f,83/255f,121/255f),out float hue,out float saturation);
            shader.SetTexture(kernel,"_TopTex",top);shader.SetTexture(kernel,"_BottomTex",bottom);shader.SetTexture(kernel,"_Result",result);
            shader.SetFloat("_HueShift",hue);shader.SetFloat("_SaturationScale",saturation);shader.SetInt("_HasBottom",1);
            shader.Dispatch(kernel,Mathf.CeilToInt(top.width/8f),Mathf.CeilToInt(top.height/8f),1);
            output=new Texture2D(top.width,top.height,TextureFormat.RGBA32,false);
            RenderTexture.active=result;output.ReadPixels(new Rect(0,0,top.width,top.height),0,0);output.Apply(false,true);
            return output;
        }
        catch(Exception error){Error=error.Message;Logger.LogError(error);if(output!=null)Destroy(output);throw;}
        finally
        {
            RenderTexture.active=previous;
            if(result!=null){result.Release();Destroy(result);}
            if(top!=null)Destroy(top);if(bottom!=null)Destroy(bottom);
        }
    }
    private static Texture2D ReadLayer(string path)
    {
        var texture=new Texture2D(2,2,TextureFormat.RGBA32,false);
        try{if(!texture.LoadImage(File.ReadAllBytes(path),true))throw new IOException("Invalid Wardrobe PNG: "+Path.GetFileName(path));return texture;}
        catch{Destroy(texture);throw;}
    }
    private void OnDestroy(){foreach(var texture in blue.Values)if(texture!=null)Destroy(texture);blue.Clear();}
}
