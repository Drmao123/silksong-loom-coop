using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using GlobalEnums;
using HarmonyLib;
using UnityEngine;

namespace LoomCoop;

public sealed partial class Bridge
{
    private void PatchRoomSettings()
    {
        Patch("SilksongMultiplayer.RoomSettingsMenu", "Build", null, nameof(RoomSettingsBuilt));
        Patch("SilksongMultiplayer.RoomSettingsMenu", "Save", null, nameof(RoomSettingsSaved));
        foreach (string method in new[] { "Update", "OpenInGame", "SetPauseMenu" })
            harmony.Patch(AccessTools.Method(T("SilksongMultiplayer.RoomSettingsMenu"), method)
                ?? throw new MissingMethodException("RoomSettingsMenu", method),
                transpiler: new HarmonyMethod(typeof(Bridge), nameof(RoomSettingsPauseReads)));
    }
    private static IEnumerable<CodeInstruction> RoomSettingsPauseReads(IEnumerable<CodeInstruction> instructions, MethodBase __originalMethod)
    {
        var code = instructions.ToList();
        var field = AccessTools.Field(typeof(GameManager), "isPaused");
        int replaced = 0;
        foreach (var op in code)
        {
            if (op.opcode != OpCodes.Ldfld || !Equals(op.operand, field)) continue;
            // Preserve labels/exception boundaries and the GameManager stack
            // argument. Only these UI permission reads change; no world state
            // or paused flag is temporarily faked for the rest of the frame.
            op.opcode = OpCodes.Call; op.operand = AccessTools.Method(typeof(Bridge), nameof(RoomSettingsPauseContext)); replaced++;
        }
        if (replaced != 1) throw new InvalidOperationException("Unsupported RoomSettingsMenu pause read: " + __originalMethod.Name + " count=" + replaced);
        return code;
    }
    private static bool RoomSettingsPauseContext(GameManager gm) => gm != null && (gm.isPaused
        || Self.Active && Self.realtimeMenuOpen && !gm.IsInSceneTransition && gm.GameState == GameState.PLAYING
            && gm.ui != null && gm.ui.uiState == UIState.PAUSED);
    private static void RoomSettingsBuilt(Component __instance)
    {
        if (!Self.Active || Value(__instance, "canvasObject") is not GameObject canvas) return;
        foreach (var label in canvas.GetComponentsInChildren(T("UnityEngine.UI.Text"), true))
        {
            if (Value(label, "text") is not string text) continue;
            string changed = text.Replace("血量加成对场上的敌人立即生效", "圣所 Boss 血量加成下一场生效，本场倍率见左上角")
                .Replace("HP bonuses apply to enemies already on screen at once", "Sanctum Boss HP changes apply next fight; the current multiplier is shown at top left");
            if (changed != text) Set(label, "text", changed);
        }
    }
    private static void RoomSettingsSaved()
    {
        if (!Self.Active || !Self.Authority) return;
        Self.status = "房间设置已保存；Boss 血量加成下一场生效";
        Self.Logger.LogInfo("ROOM HP saved bonus=" + RoomBossBonus + "; applies=next-fight; currentScale=" + Self.RoundHealthScale);
    }
}
