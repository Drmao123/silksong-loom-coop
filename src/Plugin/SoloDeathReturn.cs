using System;
using System.Collections;
using System.Linq;
using LoomCoop.Core;
using UnityEngine;

namespace LoomCoop;

public sealed partial class Bridge
{
    private string soloDeathSpot = "", soloDeathAttempt = "";
    private int soloDeathSerial;
    private string SoloDeathMarker => (string)Prop("Godhome.Hk1Lobby", "DeathReturnPrefix")! + soloDeathSpot;
    private void PatchSoloDeathReturn()
    {
        _ = Member(T("Godhome.ModeController"), "returnStatue");
        _ = Member(T("Godhome.ModeController"), "fightSerial");
        _ = Member(T("Godhome.Sanctum"), "ReturnGates");
        _ = Method(T("Godhome.Hk1Lobby"), "AddDeathMarker");
        Patch("Godhome.ModeController", "OnHeroDying", nameof(CaptureSoloDeathSpot), nameof(SoloDeathHandled));
        Patch("Godhome.ModeController", "FilterTransition", nameof(SoloTransitionAvailable), nameof(RouteSoloDeath));
        Patch("Godhome.Sanctum", "BuildReturnGates", null, nameof(SoloGatesBuilt));
    }
    private void ClearSoloDeathReturn() { soloDeathSpot = soloDeathAttempt = ""; soloDeathSerial = 0; }
    private static void CaptureSoloDeathSpot(object __instance)
    {
        var self = Self;
        self.ClearSoloDeathReturn();
        string? spot = Value(__instance, "returnStatue") as string;
        if (!SoloDeathReturn.Eligible(self.Round, self.roster.Length, State == "Fight" || State == "Won", spot,
            self.coopRun != null, (bool)Prop("Godhome.Hk1Lobby", "Active")!)) return;
        self.soloDeathSpot = spot!; self.soloDeathAttempt = self.attempt;
        self.soloDeathSerial = (int)Value(__instance, "fightSerial")!;
        // The native dying handler still marks Died, fails the attempt and
        // runs the normal nonlethal death/restore sequence.
        self.EnsureSoloDeathMarker();
        self.Logger.LogInfo("SOLO DEATH captured statue=" + spot + "; native death and failure result retained");
    }
    private static void SoloDeathHandled(bool __result)
    { if (!__result) Self.ClearSoloDeathReturn(); }
    private static void SoloGatesBuilt() => Self.EnsureSoloDeathMarker();
    private void EnsureSoloDeathMarker()
    {
        if (soloDeathSpot.Length == 0 || soloDeathAttempt != attempt || !Round) return;
        var gates = Prop("Godhome.Sanctum", "ReturnGates") as IDictionary;
        string gateName = (string)Call("Godhome.Sanctum", "ReturnGateName", soloDeathSpot)!;
        if (gates?[gateName] is not Component gate || gate == null || !gate.gameObject.scene.IsValid() || !gate.gameObject.scene.isLoaded) return;
        var scene = gate.gameObject.scene;
        if (scene.GetRootGameObjects().Any(g => g.name == SoloDeathMarker)) return;
        // Reuse Godhome's initialized standing RespawnMarker builder. The
        // marker has the same physical position as the victory return gate.
        Call("Godhome.Hk1Lobby", "AddDeathMarker", scene, soloDeathSpot, gate.gameObject, gate.transform);
        Logger.LogInfo("SOLO DEATH standing respawn marker ready at " + gateName);
    }
    private static void SoloTransitionAvailable(GameManager __0, out bool __state) => __state = Value(__0, "sceneLoad") == null;
    private static void RouteSoloDeath(object __instance, GameManager __0, GameManager.SceneLoadInfo __1, bool __state)
    {
        var self = Self;
        if (!__state || self.soloDeathSpot.Length == 0 || !self.Round || self.soloDeathAttempt != self.attempt || self.roster.Length != 1
            || State != "ToLobby" || (int)Value(__instance, "fightSerial")! != self.soloDeathSerial
            || __1.SceneName != (string)Prop("Godhome.Lobby", "SanctumScene")!) return;
        // Run AFTER the native filter has restored the snapshot. Clear its
        // temporary bench spawn exactly as Godhome does for its HK1 markers.
        __0.playerData.ResetTempRespawn();
        __1.EntryGateName = self.SoloDeathMarker;
        Set(__1, "SceneResourceLocation", null);
        __0.RespawningHero = true;
        self.EnsureSoloDeathMarker();
        self.Logger.LogInfo("SOLO DEATH redirect to statue=" + self.soloDeathSpot + "; marker=" + __1.EntryGateName + "; respawning=True; victory=False");
    }
}
