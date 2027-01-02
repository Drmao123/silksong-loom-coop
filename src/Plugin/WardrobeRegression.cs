using System;
using System.Collections;
using LoomCoop.Core;
using LoomCoop.Wardrobe;
using UnityEngine;
namespace LoomCoop;
public sealed partial class Bridge
{
    private IEnumerator RunWardrobeRegression()
    {
        while(Scene!="Menu_Title")yield return null;
        var wardrobe=CoopWardrobe.Instance;
        var root=new GameObject("LoomCoop_inactive_wardrobe_probe");root.SetActive(false);DontDestroyOnLoad(root);
        var original=new Texture2D(8,8,TextureFormat.RGBA32,false){name="atlas2"};
        var pattern=new Color32[64];
        for(int i=0;i<pattern.Length;i++)pattern[i]=i%2==0?new Color32(180,50,70,255):new Color32(240,240,240,0);
        original.SetPixels32(pattern);original.Apply();
        wardrobe.Resolve("Knight",original);
        float until=Time.realtimeSinceStartup+45;
        while(wardrobe.Loading && Time.realtimeSinceStartup<until)yield return null;
        var custom=new Texture2D(2,2);
        var material=new Material(Shader.Find("Sprites/Default"));material.mainTexture=original;
        try
        {
            var blue=wardrobe.Resolve("Knight",original);
            if(blue==null || wardrobe.Resolve("Enemy",original)!=null)throw new InvalidOperationException("Wardrobe native texture identity/scope mismatch");
            var second=new Texture2D(8,8,TextureFormat.RGBA32,false){name="atlas2"};
            if(wardrobe.Resolve("Knight",second)!=null)throw new InvalidOperationException("Same-name different native textures shared a cached atlas");
            while(wardrobe.Loading)yield return null;
            if(wardrobe.Resolve("Knight",second)==blue)throw new InvalidOperationException("Native identity cache collision");
            Destroy(second);
            if(CoopWardrobe.BluePixel(pattern[1]).a!=0 || CoopWardrobe.BluePixel(pattern[0]).b<=CoopWardrobe.BluePixel(pattern[0]).r)
                throw new InvalidOperationException("Native palette/alpha preservation failed");
            DressView Create(string name){var child=new GameObject(name);child.transform.SetParent(root.transform);return new DressView{Renderer=child.AddComponent<MeshRenderer>()};}
            var own=Create("self");var peer=Create("peer");own.Renderer.sharedMaterial=peer.Renderer.sharedMaterial=material;
            var block=new MaterialPropertyBlock();int unrelated=Shader.PropertyToID("_LoomProbeOther");block.SetFloat(unrelated,0.375f);own.Renderer.SetPropertyBlock(block);
            void Expect(DressView view,Texture wanted){view.Renderer.GetPropertyBlock(block);var actual=block.GetTexture(DressTexture)??view.Renderer.sharedMaterial.mainTexture;if(actual!=wanted)throw new InvalidOperationException("Per-view wardrobe texture did not match mode");}
            foreach(LocalDressMode mode in Enum.GetValues(typeof(LocalDressMode)))
            {
                ApplyDressTexture(own,LocalDress.Blue(mode,true,"default")?blue:null,original);
                ApplyDressTexture(peer,LocalDress.Blue(mode,false,"default")?blue:null,original);
                Expect(own,mode==LocalDressMode.BlueSelf?blue:original);Expect(peer,mode==LocalDressMode.BlueTeammates?blue:original);
                if(material.mainTexture!=original)throw new InvalidOperationException("Wardrobe mutated shared material");
                own.Renderer.GetPropertyBlock(block);if(block.GetFloat(unrelated)!=0.375f)throw new InvalidOperationException("Wardrobe erased another renderer property");
            }
            // Native SkinLock switches to imported textures before this postfix.
            ApplyDressTexture(own,blue,original);own.Renderer.GetPropertyBlock(block);block.SetTexture(DressTexture,custom);own.Renderer.SetPropertyBlock(block);
            ApplyDressTexture(own,null,custom);Expect(own,custom);
            ApplyDressTexture(peer,blue,original);ApplyDressTexture(peer,null,original);Expect(peer,original);
            Logger.LogInfo("WARDROBE REGRESSION native: PASS; current native texture, identity cache, alpha preservation; three local modes; shared-material isolation; custom-skin handoff; restoration; unrelated properties preserved; no hero/save/network changed");
        }
        finally{Destroy(root);Destroy(material);Destroy(original);Destroy(custom);}
    }
}
