using GlobalEnums;
using UnityEngine;

namespace LoomCoop;

public sealed partial class Bridge
{
    private bool lobbyRecoveryPending;
    private static void QueueLobbyRecovery()
    {
        // Godhome restores PlayerData but XvX's cocoon/physics state lives
        // elsewhere. Recover only after an actual arena return, not hub walks.
        if (Self.Active && (Self.Round || (bool)Api("KnockedDown") || Self.observedDown)) Self.lobbyRecoveryPending = true;
    }
    private void TickLobbyRecovery()
    {
        if (!lobbyRecoveryPending) return;
        var gm = GameManager.SilentInstance;
        var hero = HeroController.SilentInstance;
        if (State != "Lobby" || gm == null || hero == null || gm.IsInSceneTransition
            || gm.GameState != GameState.PLAYING || hero.cState.dead || gm.RespawningHero) return;
        // Use XvX's existing stand-up path: restores collider/rigidbody, broadcasts
        // local knockdown=false, unhides the avatar and releases spectating.
        // Never remove another mod's input or invulnerability sources.
        bool wasDown = (bool)Api("KnockedDown");
        var revives = T("SilksongMultiplayer.BossRevives");
        HarmonyLib.AccessTools.Field(revives, "fightOn").SetValue(null, false);
        HarmonyLib.AccessTools.Field(revives, "used").SetValue(null, 0);
        HarmonyLib.AccessTools.Field(revives, "standUpPending").SetValue(null, false);
        HarmonyLib.AccessTools.Field(revives, "exhaustedAnnounced").SetValue(null, false);
        Call("SilksongMultiplayer.BossRevives", "StopSpectate");
        if (wasDown || observedDown) { if(!wasDown) ApiSet("KnockedDown",true); Call("SilksongMultiplayer.BossRevives", "StandUp"); }
        // Native scene recovery can already have cleared the local flag, in
        // which case StandUp would not broadcast. Publish the settled state
        // anyway; presence also repairs the remote child if that packet is lost.
        Call("SilksongMultiplayer.BossRevives", "SetHidden", false);
        Call("SilksongMultiplayer.NetworkDataSender", "PlayerKnockDown", false);
        observedDown = false; observedDownAttempt = ""; nextPresence = 0;
        ApiSet("AllPlayerKnockedDown", false);
        ApiSet("Suicide", false);
        ApiSet("pendingWipeDeathUntil", 0f);
        hero.MaxHealth();
        hero.RefillSilkToMaxSilent();
        lobbyRecoveryPending = false;
        Logger.LogInfo("LOBBY RECOVERY complete; wasCocoon=" + wasDown
            + "; knockedDown=" + Api("KnockedDown") + "; hp=" + hero.playerData.health
            + "; silk=" + hero.playerData.silk + "; body=" + hero.GetComponent<Rigidbody2D>().bodyType);
    }
}
