using System;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using HutongGames.PlayMaker;
using LoomCoop.Core;
using UnityEngine;
using UnityEngine.SceneManagement;
namespace LoomCoop;
public sealed partial class Bridge
{
    private MethodInfo originalKnockPrefix=null!;
    private Harmony? originalKnockOwner;
    private HarmonyMethod? originalKnockMetadata;
    private PlayMakerFSM? cloverTerminalMaster;
    private float cloverTerminalScan;
    private string cloverTerminalAttempt="";
    private sealed class AttackExpiry { public bool Hidden; }
    private readonly ConditionalWeakTable<Component,AttackExpiry> attackExpiry=new();
    private void PatchDeathAndEffects()
    {
        originalKnockPrefix=Method(T("SilksongMultiplayer.PlayerNetworkSync+Patch_TakeHealth"),"Prefix");
        var health=AccessTools.Method(typeof(PlayerData),"TakeHealth");
        var old=Harmony.GetPatchInfo(health)?.Prefixes.FirstOrDefault(p=>p.PatchMethod==originalKnockPrefix)
            ?? throw new InvalidOperationException("Native XvX knockdown prefix not found");
        originalKnockOwner=new Harmony(old.owner);
        originalKnockMetadata=new HarmonyMethod(originalKnockPrefix){priority=old.priority,before=old.before,after=old.after};
        harmony.Unpatch(health,originalKnockPrefix);
        harmony.Patch(health,new HarmonyMethod(typeof(Bridge),nameof(HealthAfterShieldsPrefix)){priority=Priority.First},
            new HarmonyMethod(typeof(Bridge),nameof(HealthAfterShieldsPostfix)){priority=Priority.Last});
        Patch("SilksongMultiplayer.AttackAnimTimeCounter","Update",null,nameof(ExpireRemoteAttack));
        Patch("SilksongMultiplayer.AttackAnimTimeCounter","SetRemainDuration",null,nameof(RearmRemoteAttack));
        Patch("GameManager","BeginSceneTransition",nameof(KeepVerifiedRunStage),null,new[]{typeof(GameManager.SceneLoadInfo)});
    }
    private void RestoreNativeKnockPatch()
    {
        if(originalKnockOwner==null || originalKnockMetadata==null)return;
        var health=AccessTools.Method(typeof(PlayerData),"TakeHealth");
        if(!(Harmony.GetPatchInfo(health)?.Prefixes.Any(p=>p.PatchMethod==originalKnockPrefix)??false))
            originalKnockOwner.Patch(health,originalKnockMetadata);
        originalKnockOwner=null;originalKnockMetadata=null;
    }
    private static bool HealthAfterShieldsPrefix(PlayerData __instance,int amount,bool hasBlueHealth,bool allowFracturedMaskBreak,out bool __state)
    {
        var self=Self;var hero=HeroController.SilentInstance;
        bool scoped=self.Active && Members.Length>1 && hero!=null && ReferenceEquals(hero.playerData,__instance);
        bool forced=(bool)Api("Suicide") || (bool)Api("AllPlayerKnockedDown");
        __state=scoped && !forced && !(bool)Api("KnockedDown");
        if(scoped && !forced)return !(bool)Api("KnockedDown");
        return (bool)self.originalKnockPrefix.Invoke(null,new object[]{amount,hasBlueHealth,allowFracturedMaskBreak});
    }
    private static void HealthAfterShieldsPostfix(PlayerData __instance,bool __state)
    {
        if(!__state || (bool)Api("KnockedDown") || __instance.health>0 || __instance.healthBlue>0)return;
        var hero=HeroController.SilentInstance;if(hero==null)return;
        // The original game has already applied blue masks, overflow and
        // fractured-mask protection. Keep native death checks from firing.
        __instance.health=1;ApiSet("KnockedDown",true); Self.observedDown=true; Self.observedDownAttempt=Self.attempt;
        hero.acceptingInput=false;hero.GetComponent<Rigidbody2D>().bodyType=RigidbodyType2D.Static;
        var collider=Call("SilksongMultiplayer.SilksongMultiplayerAPI","GetHeroBoxCollider") as Collider2D;
        if(collider!=null)collider.enabled=false;
        Call("SilksongMultiplayer.NetworkDataSender","PlayerKnockDown",true);
        Call("SilksongMultiplayer.BossRevives","OnKnockedDown");
        Call("SilksongMultiplayer.SilksongMultiplayerAPI","CheckTeamWipe");
        Self.Logger.LogInfo("POST-SHIELD knockdown after native health settlement");
    }
    private static void ExpireRemoteAttack(Component __instance)
    {
        if(!Self.Active || Convert.ToSingle(Value(__instance,"remainDuration"))>0)return;
        var state=Self.attackExpiry.GetOrCreateValue(__instance);if(state.Hidden)return;
        if(__instance.GetComponentInParent(T("SilksongMultiplayer.PlayerAvatar"))==null)return;
        state.Hidden=true;
        var animator=__instance.GetComponent<tk2dSpriteAnimator>();if(animator!=null){animator.Stop();animator.enabled=false;}
        var sprite=__instance.GetComponent<tk2dBaseSprite>();if(sprite!=null){var color=sprite.color;color.a=0;sprite.color=color;}
        foreach(var renderer in __instance.GetComponents<Renderer>())renderer.enabled=false;
    }
    private static void RearmRemoteAttack(Component __instance)
    {
        if(!Self.Active || __instance.GetComponentInParent(T("SilksongMultiplayer.PlayerAvatar"))==null)return;
        if(!(Convert.ToSingle(Value(__instance,"remainDuration"))>0))return;
        Self.attackExpiry.GetOrCreateValue(__instance).Hidden=false;
        var animator=__instance.GetComponent<tk2dSpriteAnimator>();if(animator!=null)animator.enabled=true;
        foreach(var renderer in __instance.GetComponents<Renderer>())renderer.enabled=true;
    }
    private bool CloverTerminalEvidence()
    {
        if(!Round || GeometryBoss!="clover_dancers")return false;
        if(cloverTerminalAttempt==attempt)return true;
        if(cloverTerminalMaster==null && Time.unscaledTime>=cloverTerminalScan)
        {
            cloverTerminalScan=Time.unscaledTime+0.5f;
            var scene=SceneManager.GetSceneByName("Clover_10");
            if(scene.IsValid() && scene.isLoaded)cloverTerminalMaster=scene.GetRootGameObjects()
                .SelectMany(g=>g.GetComponentsInChildren<PlayMakerFSM>(true))
                .FirstOrDefault(f=>f.gameObject.name=="Dancer Control" && f.FsmName=="Control");
        }
        return cloverTerminalMaster!=null && NativeBossFlow.CloverTerminal(cloverTerminalMaster.ActiveStateName,
            cloverTerminalMaster.FsmVariables.FindFsmInt("Dancers Killed")?.Value??0);
    }
    private bool BlockCloverStory(Fsm fsm,FsmState? next)
    {
        if(!Round || GeometryBoss!="clover_dancers" || !IsArenaObject(fsm.GameObject) || fsm.Name!="Scene End" || next?.Name!="Exit Memory")return false;
        // The native Scene End event is emitted by the completed encounter.
        // Latch it before rejecting its story transition. Complete on Update,
        // after PlayMaker unwinds, to avoid reentrant OnWin during a transition.
        if(Authority && mode==Phase.Fighting && NativeBossFlow.CloverFinalEvent(
            fsm.GameObject.scene.name,fsm.GameObject.name,fsm.Name,next.Name))
            cloverTerminalAttempt=attempt;
        Logger.LogInfo("CLOVER story Exit Memory held for authoritative stage completion");return true;
    }
    private void FinishCloverStage()
    {
        if(State=="Fight" && !wonAnnounced)InvokeController("OnWin","verified Clover terminal: both dancers defeated");
        if(State=="Won" && wonAnnounced && coopRun!=null)coopRun.ContinueRequested=true;
    }
    private static bool KeepVerifiedRunStage(GameManager.SceneLoadInfo __0)
    {
        var self=Self;
        if(!self.Round || self.applying || self.coopRun==null || self.coopRun.Finalizing || State!="Won")return true;
        self.coopRun.ContinueRequested=true;
        self.Logger.LogInfo("RUN verified stage holds native story exit to "+__0.SceneName);return false;
    }
}
