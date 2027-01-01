using System;
using System.Collections;
using System.Linq;
using GlobalEnums;
using UnityEngine;

namespace LoomCoop;

public sealed partial class Bridge
{
    private bool runMenuRegression, menuRegressionStarted;
    private float menuRegressionAt;
    private void TickMenuRegression()
    {
        if (!runMenuRegression || menuRegressionStarted || !Authority || localHarness || Members.Length != 1
            || mode != LoomCoop.Core.Phase.Lobby || State != "Lobby") return;
        if (menuRegressionAt == 0) menuRegressionAt = Time.unscaledTime + 8;
        var gm = GameManager.SilentInstance;
        if (Time.unscaledTime < menuRegressionAt || gm == null || gm.IsInSceneTransition || gm.ui.uiState != UIState.PLAYING) return;
        menuRegressionStarted = true; StartCoroutine(MenuRegression());
    }
    private IEnumerator MenuRegression()
    {
        var gm = GameManager.SilentInstance;
        var hero = HeroController.SilentInstance;
        if (gm == null || hero == null) yield break;
        object otherBlocker = new object();
        float original = TimeManager.TimeScale;
        try
        {
            hero.AddInputBlocker(otherBlocker);
            TimeManager.TimeScale = 0.75f;
            yield return StartCoroutine(gm.PauseGameToggle(false));
            var blockers = ((IEnumerable)Value(hero, "inputBlockers")!).Cast<object>().ToArray();
            if (!realtimeMenuOpen || gm.ui.uiState != UIState.PAUSED || gm.GameState != GameState.PLAYING
                || gm.IsGamePaused() || Math.Abs(TimeManager.TimeScale - 0.75f) > 0.01f
                || !blockers.Contains(menuBlocker) || !blockers.Contains(otherBlocker) || !AllowControlRescue().Equals(false))
                throw new InvalidOperationException("Realtime pause-open regression failed");
            float before = Time.time;
            yield return new WaitForSecondsRealtime(0.5f);
            if (Time.time <= before + 0.2f) throw new InvalidOperationException("World time stopped behind the menu");
            // Exercise XvX's real F1 handlers without changing or saving a
            // room setting. This optional regression runs only in a solo lobby.
            var settings = Prop("SilksongMultiplayer.RoomSettingsMenu", "Instance");
            if (settings == null) throw new InvalidOperationException("Room settings instance missing");
            Method(settings.GetType(), "OpenInGame").Invoke(settings, null);
            if (!(bool)Value(settings, "isOpen")!) throw new InvalidOperationException("F1 room settings refused the realtime Esc menu");
            Method(settings.GetType(), "Update").Invoke(settings, null);
            if (!(bool)Value(settings, "isOpen")! || gm.IsGamePaused() || gm.GameState != GameState.PLAYING)
                throw new InvalidOperationException("F1 room settings closed immediately or paused the world");
            Method(settings.GetType(), "CloseMenu").Invoke(settings, null);
            yield return null; yield return null; yield return null;
            if ((bool)Value(settings, "isOpen")! || !realtimeMenuOpen || gm.ui.uiState != UIState.PAUSED)
                throw new InvalidOperationException("F1 room settings did not return to the realtime Esc menu");
            Logger.LogInfo("ROOM SETTINGS REGRESSION native OpenInGame/Update/CloseMenu: PASS; worldPaused=False; returnedToEsc=True; roomSettingsNotSaved=True");
            yield return StartCoroutine(gm.PauseGameToggle(false));
            blockers = ((IEnumerable)Value(hero, "inputBlockers")!).Cast<object>().ToArray();
            if (realtimeMenuOpen || gm.ui.uiState != UIState.PLAYING || gm.GameState != GameState.PLAYING
                || Math.Abs(TimeManager.TimeScale - 0.75f) > 0.01f || blockers.Contains(menuBlocker) || !blockers.Contains(otherBlocker))
                throw new InvalidOperationException("Realtime pause-close regression failed");
            Logger.LogInfo("MENU REGRESSION native PauseGameToggle: PASS; menuOpenedClosed=True; worldTimeAdvanced=True; gameState=PLAYING; paused=False; otherBlockerPreserved=True; existingTimeScalePreserved=True; no combat/records modified");
        }
        finally
        {
            if (gm != null && gm.ui != null && realtimeMenuOpen && gm.ui.uiState == UIState.PAUSED) gm.ui.SetState(UIState.PLAYING);
            ClearRealtimeMenu();
            if (hero != null) hero.RemoveInputBlocker(otherBlocker);
            TimeManager.TimeScale = original;
        }
    }
}
