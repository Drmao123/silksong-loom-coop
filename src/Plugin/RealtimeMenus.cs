using System;
using System.Collections;
using GlobalEnums;
using UnityEngine;

namespace LoomCoop;

public sealed partial class Bridge
{
    private bool realtimeMenuOpen, realtimeMenuBusy;
    private HeroController? menuHero;
    private sealed class RealtimeMenuBlocker { }
    private readonly object menuBlocker = new RealtimeMenuBlocker();
    private static bool RealtimePause(GameManager __instance, bool __0, ref IEnumerator __result)
    {
        if (!Self.Active) return true;
        __result = Self.ToggleRealtimeMenu(__instance, __0);
        return false;
    }
    private IEnumerator ToggleRealtimeMenu(GameManager gm, bool playSound)
    {
        if (realtimeMenuBusy) yield break;
        if (!realtimeMenuOpen && (gm.TimeSlowed || GenericMessageCanvas.IsActive || gm.GameState != GameState.PLAYING
            || gm.playerData.disablePause || (InteractManager.BlockingInteractable != null && !gm.playerData.atBench))) yield break;
        realtimeMenuBusy = true;
        var input = gm.inputHandler;
        try
        {
            if (realtimeMenuOpen)
            {
                gm.ui.SetState(UIState.PLAYING);
                ClearRealtimeMenu();
                MenuButtonList.ClearAllLastSelected();
                if (playSound) gm.ui.uiAudioPlayer.PlayUnpause();
            }
            else
            {
                realtimeMenuOpen = true;
                menuHero = HeroController.SilentInstance;
                if (menuHero != null) menuHero.AddInputBlocker(menuBlocker);
                // Keep GameState PLAYING, isPaused=false and all time controls
                // untouched. Only UI and this local input blocker change.
                gm.ui.SetState(UIState.PAUSED);
                gm.gameCams.MoveMenuToHUDCamera();
                input.StopUIInput();
                if (playSound) gm.ui.uiAudioPlayer.PlayPause();
            }
            input.PreventPause();
            Logger.LogInfo("REALTIME MENU open=" + realtimeMenuOpen + "; gameState=" + gm.GameState
                + "; paused=" + gm.IsGamePaused() + "; timeScale=" + Time.timeScale);
            yield return new WaitForSecondsRealtime(0.3f);
        }
        finally
        {
            realtimeMenuBusy = false;
            if (input != null) input.AllowPause();
        }
    }
    private void ClearRealtimeMenu()
    {
        if (menuHero != null) menuHero.RemoveInputBlocker(menuBlocker);
        menuHero = null; realtimeMenuOpen = false;
    }
    private void TickRealtimeMenu()
    {
        if (!realtimeMenuOpen) return;
        var gm = GameManager.SilentInstance;
        if (!Active || gm == null || gm.IsInSceneTransition || gm.GameState != GameState.PLAYING
            || gm.ui == null || gm.ui.uiState != UIState.PAUSED) ClearRealtimeMenu();
    }
    // Inventory uses the same native world-pause helper. Keep its own blocker,
    // but don't let it freeze everyone else's simulation either.
    private static bool NativeWorldPause() => !Self.Active;
    private static void RealtimeMenuCursor(InputHandler __instance, ref bool __0)
    {
        // Native InputHandler.Update hides the cursor every frame while
        // gm.isPaused=false. Use its own cursor/event path for this local UI,
        // without making the world paused just to show the pointer.
        var gm = GameManager.SilentInstance;
        if (Self.Active && Self.realtimeMenuOpen && gm != null && !gm.IsInSceneTransition
            && gm.ui != null && gm.ui.uiState == UIState.PAUSED)
            __0 = !(bool)Value(__instance, "_controllerPressed")!;
    }
    private static bool StuckDiagnostic(object __instance)
    {
        if (!Self.Active || !Self.realtimeMenuOpen) return true;
        Set(__instance, "stuckSince", -1f); Set(__instance, "reported", false); return false;
    }
}
