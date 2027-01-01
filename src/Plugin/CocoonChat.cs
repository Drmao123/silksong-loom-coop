using System;
using BepInEx.Configuration;
using HarmonyLib;
using GlobalEnums;
using LoomCoop.Core;
using UnityEngine;

namespace LoomCoop;

public sealed partial class Bridge
{
    private bool cocoonChatOpen;
    private ConfigEntry<bool> cocoonChatEnabled = null!;
    private Func<bool> cocoonInRoom = null!, cocoonRoomCovered = null!, cocoonSkinCovered = null!;
    private void PatchCocoonChat()
    {
        // Resolve internal XvX members once at startup, including paths used
        // only while down. Do not discover them by scanning assemblies in combat.
        Func<bool> BindBool(string type, string property) => (Func<bool>)Delegate.CreateDelegate(typeof(Func<bool>),
            AccessTools.PropertyGetter(T(type), property) ?? throw new MissingMemberException(type, property));
        cocoonChatEnabled = (ConfigEntry<bool>)(Prop("SilksongMultiplayer.ChatUI", "enabledEntry")
            ?? throw new InvalidOperationException("Native chat config was not initialized"));
        cocoonInRoom = BindBool("SilksongMultiplayer.ChatUI", "InRoom");
        cocoonRoomCovered = BindBool("SilksongMultiplayer.RoomSettingsMenu", "CoversOthers");
        cocoonSkinCovered = BindBool("SilksongMultiplayer.SkinMenu", "CoversOthers");
        // RuntimeFeedbackUI belongs to the global namespace in supplied XvX.
        // A direct reference makes an incorrect name a build error.
        _ = global::RuntimeFeedbackUI.IsOpen;
        _ = cocoonInRoom(); _ = cocoonRoomCovered(); _ = cocoonSkinCovered();
        Patch("SilksongMultiplayer.ChatUI", "CanOpen", null, nameof(CanOpenCocoonChat));
        Patch("SilksongMultiplayer.ChatUI", "Open", null, nameof(CocoonChatOpened));
        Patch("SilksongMultiplayer.ChatUI", "Close", nameof(PrepareCocoonChatClose), nameof(CocoonChatClosed));
        Patch("SilksongMultiplayer.ChatUI", "UpdateOpen", nameof(CocoonChatUpdate));
        Logger.LogInfo("CHAT BINDINGS verified: global RuntimeFeedbackUI; cached native config and room/menu getters; no combat type lookup");
    }
    private static void CanOpenCocoonChat(ref bool __result)
    {
        var self = Self;
        if (__result || !self.Round || self.mode != Phase.Fighting || !(bool)Api("KnockedDown") || State != "Fight") return;
        if (!self.cocoonChatEnabled.Value || !self.cocoonInRoom()) return;
        var gm = GameManager.SilentInstance; var hero = HeroController.SilentInstance;
        if (gm == null || hero == null || gm.inputHandler == null) return;
        bool modal = self.realtimeMenuOpen || gm.ui == null || gm.ui.uiState != UIState.PLAYING || hero.playerData.isInventoryOpen
            || global::RuntimeFeedbackUI.IsOpen || self.cocoonRoomCovered() || self.cocoonSkinCovered();
        __result = CocoonRules.CanChat(true, true, true,
            gm.GameState == GameState.PLAYING && !gm.IsGamePaused(), gm.IsInSceneTransition || hero.cState.transitioning || hero.cState.hazardRespawning, modal);
        // Deliberately do not regain control, change acceptingInput/death,
        // remove other blockers, stand up, or restore a spent revive count.
    }
    private static void CocoonChatOpened()
    { if (Self.Active && (bool)Api("KnockedDown")) Self.cocoonChatOpen = true; }
    private static void CocoonChatClosed() => Self.cocoonChatOpen = false;
    private static void PrepareCocoonChatClose(object __instance)
    {
        if (!Self.cocoonChatOpen) return;
        var gm = GameManager.SilentInstance;
        if (gm == null || gm.IsInSceneTransition || gm.GameState != GameState.PLAYING)
            Set(__instance, "stoppedGameInput", false);
    }
    private static bool CocoonChatUpdate()
    {
        if (!Self.cocoonChatOpen) return true;
        var gm = GameManager.SilentInstance;
        if (Self.Active && Self.Round && Self.mode == Phase.Fighting && gm != null && !gm.IsInSceneTransition) return true;
        Self.CloseCocoonChat(); return false;
    }
    private void CloseCocoonChat()
    {
        if (!cocoonChatOpen) return;
        var chat = Prop("SilksongMultiplayer.ChatUI", "Instance");
        if (chat == null) { cocoonChatOpen = false; return; }
        // Native Close removes only its own blocker; the prefix preserves
        // scene-loader input locks even when Close comes from OnDisable.
        Method(chat.GetType(), "Close").Invoke(chat, null);
        cocoonChatOpen = false;
    }
}
