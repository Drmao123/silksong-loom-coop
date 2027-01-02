using System;
using System.Collections;
using System.Collections.Generic;
using BepInEx;
using UnityEngine;
namespace LoomCoop.Wardrobe;

[BepInPlugin(Id,"SilksongWardrobe Coop Adapter", "0.4.6")]
public sealed class CoopWardrobe : BaseUnityPlugin
{
    public const string Id="local.loomcoop.wardrobe";
    public static CoopWardrobe Instance=null!;
    private readonly Dictionary<Texture,Texture2D> blue=new();
    private readonly HashSet<Texture> pending=new();
    private readonly Queue<Texture> queue=new();
    private bool running;
    public bool Loading=>running;
    public string Error {get;private set;}="";
    public int LoadedCount=>blue.Count;
    private void Awake(){Instance=this;}
    public void Warm()
    {
        foreach(var collection in Resources.FindObjectsOfTypeAll<tk2dSpriteCollectionData>())
            if(collection.name=="Knight" && collection.materials!=null)
                foreach(var material in collection.materials)
                    if(material!=null && material.mainTexture!=null)Request(material.mainTexture);
    }
    public Texture? Resolve(string collection,Texture original)
    {
        if(collection!="Knight" || original==null)return null;
        if(!blue.TryGetValue(original,out var result)){Request(original);return null;}
        result.filterMode=original.filterMode;result.wrapMode=original.wrapMode;
        return result;
    }
    private void Request(Texture original)
    {
        if(blue.ContainsKey(original) || !pending.Add(original))return;
        queue.Enqueue(original);
        if(!running){running=true;StartCoroutine(Prepare());}
    }
    private IEnumerator Prepare()
    {
        while(queue.Count>0)
        {
            var original=queue.Dequeue();
            if(original==null)continue;
            Texture2D? output=null;
            Color32[]? pixels=null;
            try
            {
                output=ReadNative(original);
                pixels=output.GetPixels32();
            }
            catch(Exception e){Error=e.Message;Logger.LogError(e);if(output!=null)Destroy(output);}
            if(output==null || pixels==null)continue;
            // Use the current game's pixels and frame layout, never an old
            // atlas with matching dimensions. Keep alpha and every UV intact.
            for(int start=0;start<pixels.Length;start+=131072)
            {
                int end=Math.Min(pixels.Length,start+131072);
                for(int i=start;i<end;i++)pixels[i]=BluePixel(pixels[i]);
                yield return null;
            }
            if(original==null){Destroy(output);continue;}
            output.SetPixels32(pixels);output.Apply(false,true);
            output.name="LoomCoopBlue_"+original.name;
            blue.Add(original,output);
        }
        running=false;
    }
    public static Color32 BluePixel(Color32 c)
    {
        // Restrict recolouring to the red cloth palette. White head, dark
        // outlines, neutral effects and transparency retain their pixels.
        if(c.a==0 || c.r<35 || c.r<c.g*1.25f || c.r<c.b*1.12f)return c;
        Color.RGBToHSV(c,out float h,out float s,out float v);
        if((h>0.045f && h<0.91f) || s<0.2f)return c;
        var result=(Color32)Color.HSVToRGB(0.6131f,s*0.98f,v);
        result.a=c.a;return result;
    }
    private static Texture2D ReadNative(Texture original)
    {
        var previous=RenderTexture.active;
        var buffer=RenderTexture.GetTemporary(original.width,original.height,0,RenderTextureFormat.ARGB32,RenderTextureReadWrite.sRGB);
        Texture2D? copy=null;
        try
        {
            Graphics.Blit(original,buffer);RenderTexture.active=buffer;
            copy=new Texture2D(original.width,original.height,TextureFormat.RGBA32,false);
            copy.ReadPixels(new Rect(0,0,original.width,original.height),0,0);copy.Apply(false,false);
            return copy;
        }
        catch{if(copy!=null)Destroy(copy);throw;}
        finally{RenderTexture.active=previous;RenderTexture.ReleaseTemporary(buffer);}
    }
    private void OnDestroy(){foreach(var texture in blue.Values)if(texture!=null)Destroy(texture);blue.Clear();}
}

