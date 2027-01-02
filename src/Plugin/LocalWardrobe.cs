using System;
using System.Runtime.CompilerServices;
using BepInEx.Configuration;
using LoomCoop.Core;
using LoomCoop.Wardrobe;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace LoomCoop;
public sealed partial class Bridge
{
    private ConfigEntry<LocalDressMode> dressMode=null!;
    private readonly ConditionalWeakTable<Component,DressView> dressViews=new();
    private static readonly int DressTexture=Shader.PropertyToID("_MainTex");
    private sealed class DressView
    {
        public Renderer Renderer=null!;
        public tk2dBaseSprite Sprite=null!;
        public bool Own,Remote;
        public Texture? Applied;
        public readonly MaterialPropertyBlock Block=new();
    }
    private void PatchLocalWardrobe()
    {
        dressMode=Config.Bind("Appearance","LocalDressMode",LocalDressMode.Original,
            "Only this computer: Original, BlueTeammates, BlueSelf. Custom imported skins are preserved; no appearance setting is sent to peers.");
        Patch("SilksongMultiplayer.SkinLock","Refresh",null,nameof(RefreshLocalDress));
        Patch("SilksongMultiplayer.MultiplayerMenu","OpenSkins",nameof(OpenLocalDress));
        Patch("SilksongMultiplayer.MultiplayerMenu","RefreshRoom",null,nameof(RefreshDressLabel));
        if(dressMode.Value!=LocalDressMode.Original)CoopWardrobe.Instance.Warm();
        if(Config.Bind("Diagnostics","RunWardrobeRegression",false,"Run isolated shader/renderer checks without changing the hero, network or saves.").Value)
            StartCoroutine(RunWardrobeRegression());
    }
    private static void RefreshLocalDress(Component __instance)
    {
        if(!Self.runtimeAllowed)return;
        if(!Self.dressViews.TryGetValue(__instance,out var view))
        {
            view=new DressView{Renderer=__instance.GetComponent<Renderer>(),Sprite=__instance.GetComponent<tk2dBaseSprite>(),
                Own=__instance.GetComponent<HeroController>()!=null,Remote=__instance.GetComponent(T("SilksongMultiplayer.PlayerAvatar"))!=null};
            Self.dressViews.Add(__instance,view);
        }
        if(view.Renderer==null || view.Sprite==null || (!view.Own && !view.Remote))return;
        var material=view.Renderer.sharedMaterial;
        if(material==null || !material.HasProperty(DressTexture))return;
        var original=material.GetTexture(DressTexture);if(original==null)return;
        bool blue=Session && LocalDress.Blue(Self.dressMode.Value,view.Own,Value(__instance,"SkinName") as string);
        Texture? chosen=blue?CoopWardrobe.Instance.Resolve(view.Sprite.Collection?.name??"",original):null;
        ApplyDressTexture(view,chosen,Value(__instance,"target") as Texture??original);
    }
    private static void ApplyDressTexture(DressView view,Texture? chosen,Texture native)
    {
        view.Renderer.GetPropertyBlock(view.Block);
        var current=view.Block.GetTexture(DressTexture);
        if(chosen!=null)
        {
            // Only this renderer's override changes; source material, texture,
            // SkinSync.Own, SkinName and outbound packets are never written.
            if(current!=chosen){view.Block.SetTexture(DressTexture,chosen);view.Renderer.SetPropertyBlock(view.Block);}
            view.Applied=chosen;
        }
        else if(view.Applied!=null)
        {
            // SkinLock may already have supplied a newly selected custom atlas.
            if(current==view.Applied){view.Block.SetTexture(DressTexture,native);view.Renderer.SetPropertyBlock(view.Block);}
            view.Applied=null;
        }
    }
    private static string DressName(LocalDressMode mode) => mode==LocalDressMode.BlueTeammates?"队友蓝裙":mode==LocalDressMode.BlueSelf?"自己蓝裙":"统一原色";
    private static void RefreshDressLabel(object __instance)
    {
        if(!Self.runtimeAllowed)return;
        var label=Value(__instance,"skinsLabel") as Text;if(label==null)return;
        string own=(string)Prop("SilksongMultiplayer.SkinSync","Own")!;
        string name=LocalDress.Blue(LocalDressMode.BlueSelf,true,own)?"默认":(string)Call("SilksongMultiplayer.SkinSync","Shorten",own)!;
        label.text="皮肤："+name+" · "+DressName(Self.dressMode.Value);
        label.fontSize=26;label.resizeTextForBestFit=true;label.resizeTextMinSize=22;label.resizeTextMaxSize=26;
    }
    private static bool OpenLocalDress(object __instance)
    {
        if(!Self.runtimeAllowed)return true;
        Self.ShowLocalDress(__instance);return false;
    }
    private void ShowLocalDress(object menu)
    {
        var baseType=T("SilksongMultiplayer.MenuBase");
        var box=(RectTransform)Method(baseType,"OpenModal").Invoke(menu,new object[]{"皮肤显示（仅本机）",590f,920f});
        var explanation=(Text)Method(baseType,"AddText").Invoke(null,new object[]{box,"只改变你看到的默认角色；队友的设置和导入皮肤保持原样。",24,TextAnchor.MiddleCenter});
        PlaceDressRect(explanation.rectTransform,30,450,-30,500);
        for(int index=0;index<3;index++)
        {
            var mode=(LocalDressMode)index;
            string description=index==0?"① 统一原色：自己红裙，队友红裙":index==1?"② 区分队友：自己红裙，队友蓝裙":"③ 区分自己：自己蓝裙，队友红裙";
            var button=(Button)Method(baseType,"AddButton").Invoke(null,new object[]{box,(dressMode.Value==mode?"✓ ":"")+description,(UnityAction)(()=>
            {
                dressMode.Value=mode;if(mode!=LocalDressMode.Original)CoopWardrobe.Instance.Warm();
                RefreshDressLabel(menu);ShowLocalDress(menu);
            })});
            button.GetComponentInChildren<Text>().fontSize=28;
            PlaceDressRect((RectTransform)button.transform,40,365-index*80,-40,429-index*80);
        }
        var custom=(Button)Method(baseType,"AddButton").Invoke(null,new object[]{box,"导入／选择自定义皮肤…",(UnityAction)(()=>
        {
            Method(baseType,"CloseModal").Invoke(menu,null);
            (Value(menu,"mainGroup") as CanvasGroup)!.interactable=false;
            var skins=Prop("SilksongMultiplayer.SkinMenu","Instance");
            Method(T("SilksongMultiplayer.SkinMenu"),"Open").Invoke(skins,null);
        })});
        PlaceDressRect((RectTransform)custom.transform,40,115,-40,179);
        Method(baseType,"AddModalButtons").Invoke(menu,new object?[]{box,null,null,"完成"});
    }
    private static void PlaceDressRect(RectTransform rect,float left,float bottom,float right,float top)
    {rect.anchorMin=new Vector2(0,0);rect.anchorMax=new Vector2(1,0);rect.offsetMin=new Vector2(left,bottom);rect.offsetMax=new Vector2(right,top);}
}
