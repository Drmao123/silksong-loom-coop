using System;
using System.Collections.Generic;
using System.Linq;
using HutongGames.PlayMaker;
using HutongGames.PlayMaker.Actions;
using LoomCoop.Core;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace LoomCoop;

public sealed partial class Bridge
{
    private readonly HashSet<int> gurrPrepared = new();
    private bool nativeExtraction;
    // Recorded at the transition itself: the next native action removes the body.
    private void NoteExtraction(Fsm fsm, FsmState? next)
    {
        if (next?.Name != "Extract Kill" || !Round || !Authority || mode != Phase.Fighting || fsm.GameObject == null || !IsArenaObject(fsm.GameObject)
            || !NativeBossFlow.ExtractionKill(GeometryBoss, fsm.GameObject.name, fsm.Name, next.Name)) return;
        nativeExtraction = true;
        Logger.LogInfo("NATIVE TERMINAL extraction kill; attempt=" + attempt);
    }
    private bool DancerEndEvidence()
    {
        if (command?.Value<string>("boss") != "cogwork_dancers") return false;
        var scene = SceneManager.GetSceneByName("Cog_Dancers_boss");
        var entry = SceneManager.GetSceneByName("Cog_Dancers");
        if (!scene.IsValid() || !scene.isLoaded || !entry.IsValid() || !entry.isLoaded) return false;
        var master = scene.GetRootGameObjects().FirstOrDefault(g => g.name == "Dancer Control")?.GetComponents<PlayMakerFSM>().FirstOrDefault(f => f.FsmName == "Control");
        var sequence = entry.GetRootGameObjects().FirstOrDefault(g => g.name == "Boss Scene")?.GetComponents<PlayMakerFSM>().FirstOrDefault(f => f.FsmName == "Sequence");
        return master != null && sequence != null && NativeBossFlow.DancerTerminal("cogwork_dancers", master.ActiveStateName,
            master.FsmVariables.FindFsmInt("Dancers Killed")?.Value ?? 0, sequence.ActiveStateName);
    }
    private void TickNativeBossFlow()
    {
        if(Round && Authority && mode==Phase.Fighting && CloverTerminalEvidence()) FinishCloverStage();
        if (Round && Authority && mode == Phase.Fighting && State == "Fight" && !wonAnnounced && DancerEndEvidence())
            InvokeController("OnWin", "coop verified native dancer terminal sequence");
        if (Round && Authority && mode == Phase.Fighting && State == "Fight" && !wonAnnounced && EffigyEndEvidence())
            InvokeController("OnWin", "coop verified native effigy core completion");
        if (Round && Authority && mode == Phase.Fighting && State == "Fight" && !wonAnnounced && SpecialNativeEndEvidence())
        {
            Logger.LogInfo("NATIVE TERMINAL verified boss=" + GeometryBoss + "; hostDown=" + Api("KnockedDown") + "; attempt=" + attempt);
            InvokeController("OnWin", "coop verified native special-death terminal");
        }
        if (Round && Authority && mode == Phase.Fighting && State == "Fight" && !wonAnnounced && nativeExtraction)
            InvokeController("OnWin", "coop verified native extraction kill");
    }
    private bool SpecialNativeEndEvidence()
    {
        if (!FindNativeScene()) return false;
        string key = GeometryBoss == "bell_eater" ? "Centipede Control::Control" : "::Control";
        string state = nativeSceneMachines[key].ActiveStateName;
        return NativeSceneFlow.Terminal(GeometryBoss, state) && (nativeTerminalVerified || VerifySpecialTerminal(state));
    }
    private bool VerifySpecialTerminal(string state)
    {
        var bosses = BossComponents();
        if (GeometryBoss == "bell_eater")
        {
            string Death(string name) => bosses.FirstOrDefault(b => b.gameObject.name == name)?.GetComponents<PlayMakerFSM>()
                .FirstOrDefault(f => f.FsmName == "Death Control")?.ActiveStateName ?? "";
            bellKillHit |= NativeSceneFlow.BellKillHit(Death("Giant Centipede Head"), Death("Giant Centipede Butt"));
            return NativeSceneFlow.BellTerminal(state, bellKillHit);
        }
        if (GeometryBoss != "great_conchflies") return false;
        var a = bosses.FirstOrDefault(b => b.gameObject.name == "Driller A");
        var b = bosses.FirstOrDefault(b => b.gameObject.name == "Driller B");
        return NativeSceneFlow.ConchTerminal(state, a != null && b != null,
            a == null ? 1 : Convert.ToInt32(Value(a, "hp")), b == null ? 1 : Convert.ToInt32(Value(b, "hp")));
    }
    private static bool ConchTeamDeathCheck(GetHeroCStateEvent __instance)
    {
        var self = Self;
        if (!self.Round || !self.Authority || self.GeometryBoss != "great_conchflies" || self.mode != Phase.Fighting
            || __instance.VariableName?.Value != "dead" || __instance.Fsm.ActiveStateName != "Notify Parent"
            || !self.NativeSceneMachine(__instance.Fsm) || !self.nativeSceneKeys[__instance.Fsm].EndsWith("::Death Checker", StringComparison.Ordinal)) return true;
        // This native check means "the solo hero died, cancel the killing
        // hit". A cocooned host is not a team wipe while a teammate is alive.
        bool alive = self.roster.Any(id => id == Me ? !(bool)Api("KnockedDown") && HeroController.SilentInstance != null && !HeroController.SilentInstance.cState.dead
            : self.RemoteAvatar(id) is Component avatar && !(bool)(Value(avatar, "KnockedDown") ?? true) && (string?)Value(avatar, "mapName") == Scene);
        if (!alive) return true;
        if (__instance.StoreValue != null && !__instance.StoreValue.IsNone) __instance.StoreValue.Value = false;
        if (__instance.FalseEvent != null && !string.IsNullOrEmpty(__instance.FalseEvent.Name)) __instance.Fsm.Event(__instance.FalseEvent);
        __instance.Finish(); return false;
    }
    private void PrepareGurr(Component health)
    {
        if (!Round || command?.Value<string>("boss") != "gurr" || !IsArenaObject(health.gameObject)
            || health.gameObject.name != "Bone Hunter Trapper" || !gurrPrepared.Add(health.GetInstanceID())) return;
        // Exact native Pos 1 hiding pose, before Init's half-second wait.
        // Normal Pos 1/Hiding/Burst Out still restore damage and visibility.
        health.transform.localPosition = new Vector3(-14, -0.95f, 11.95f);
        foreach (var renderer in health.GetComponents<Renderer>()) renderer.enabled = false;
        var damage = health.GetComponent<DamageHero>(); if (damage != null) damage.enabled = false;
        Logger.LogInfo("GURR native left hiding pose prepared before entry");
    }
    private bool GurrInitializing(Fsm fsm) => command?.Value<string>("boss") == "gurr" && fsm.Name == "Control"
        && fsm.GameObject != null && fsm.GameObject.name == "Bone Hunter Trapper" && IsArenaObject(fsm.GameObject)
        && NativeBossFlow.InitializingGurr(fsm.ActiveStateName);
}
