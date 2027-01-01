using System;
using System.Collections;
using System.Collections.Generic;
using HarmonyLib;
using LoomCoop.Core;
using Newtonsoft.Json.Linq;
using Steamworks;
using UnityEngine;

namespace LoomCoop;

public sealed partial class Bridge
{
    private readonly PlayerPresenceWindow presenceWindow = new();
    private sealed class PeerVisual
    {
        public Component Avatar = null!;
        public Renderer[] Renderers = Array.Empty<Renderer>();
        public bool Visible;
        public Component? Cocoon;
        public Renderer[] CocoonRenderers = Array.Empty<Renderer>();
        public Collider2D[] CocoonColliders = Array.Empty<Collider2D>();
        public bool[] OriginalRenderers = Array.Empty<bool>(), OriginalColliders = Array.Empty<bool>();
    }
    private readonly Dictionary<ulong, PeerVisual> peerVisibility = new();
    private uint presenceSequence;
    private float nextPresence;
    private bool observedDown;
    private string observedDownAttempt = "";
    private static void NoteKnockdown(bool __0)
    {
        if (Self.Round && __0) { Self.observedDown = true; Self.observedDownAttempt = Self.attempt; }
    }
    private static bool CocoonPhysics(HeroController __instance) => !(Self.Round && (bool)Api("KnockedDown")
        && __instance == HeroController.SilentInstance && __instance.GetComponent<Rigidbody2D>()?.bodyType == RigidbodyType2D.Static);
    private void TickPlayerPresence()
    {
        if (!Active || Time.unscaledTime < nextPresence || HeroController.SilentInstance is not HeroController hero || hero == null) return;
        nextPresence = Time.unscaledTime + 0.5f;
        var gm = GameManager.SilentInstance; var body = hero.GetComponent<Rigidbody2D>();
        // A real cocoon can show positive HP. Never mistake that number for
        // permission to resurrect, or use F5 to clear death/observer locks.
        if (Round && mode == Phase.Fighting && observedDown && observedDownAttempt == attempt && !(bool)Api("KnockedDown")
            && body != null && body.bodyType == RigidbodyType2D.Static && !hero.cState.dead && gm != null && !gm.IsInSceneTransition
            && !motherOwnLock && !(bool)Call("SilksongMultiplayer.EnemyGrabSync", "LocalHeroGrabbed")!)
        {
            ApiSet("KnockedDown", true); hero.acceptingInput = false;
            var box = Call("SilksongMultiplayer.SilksongMultiplayerAPI", "GetHeroBoxCollider") as Collider2D;
            if (box != null) box.enabled = false;
            Call("SilksongMultiplayer.NetworkDataSender", "PlayerKnockDown", true);
            Logger.LogWarning("COCOON reconciled observed knockdown with static body; revive limit preserved");
        }
        if (presenceSequence == uint.MaxValue) return;
        var renderers = hero.GetComponents<Renderer>();
        bool visible = Array.Exists(renderers, r => r.enabled);
        Send(new JObject { ["kind"] = "player-presence", ["token"] = sessionToken, ["seq"] = ++presenceSequence,
            ["scene"] = Scene, ["down"] = (bool)Api("KnockedDown"),
            ["hidden"] = (bool)(Prop("SilksongMultiplayer.BossRevives", "hidden") ?? false), ["visible"] = visible });
    }
    private void ReceivePlayerPresence(JObject packet, ulong sender)
    {
        if (!peers.TryGetValue(sender, out var peer) || packet["down"]?.Type != JTokenType.Boolean
            || packet["hidden"]?.Type != JTokenType.Boolean || packet["visible"]?.Type != JTokenType.Boolean) return;
        var remote = Api("remotePlayers") as IDictionary;
        var avatar = remote?[new CSteamID(sender)] as Component;
        if (avatar == null || !presenceWindow.Accept(sender, packet.Value<string>("token") ?? "", peer.Token,
            packet.Value<uint>("seq"), packet.Value<string>("scene") ?? "")) return;
        Set(avatar, "mapName", packet.Value<string>("scene"));
        bool down = packet.Value<bool>("down");
        Set(avatar, "KnockedDown", down); Set(avatar, "ReviveHidden", down && packet.Value<bool>("hidden"));
        if (!peerVisibility.TryGetValue(sender, out var visual) || visual.Avatar != avatar)
        {
            if (visual != null) RestorePeerCocoon(visual);
            visual = new PeerVisual { Avatar = avatar, Renderers = avatar.GetComponents<Renderer>() };
            peerVisibility[sender] = visual;
        }
        visual.Visible = packet.Value<bool>("visible");
        ApplyPeerCocoon(visual, Scene);
    }
    private void ApplyPeerVisibility()
    {
        if (!Active) return;
        foreach (var peer in peerVisibility.Values)
        {
            if (peer.Avatar == null) continue;
            foreach (var renderer in peer.Renderers) if (renderer != null) renderer.enabled = peer.Visible;
            ApplyPeerCocoon(peer, Scene);
        }
    }
    private void ResetPresence()
    {
        foreach (var visual in peerVisibility.Values) RestorePeerCocoon(visual);
        presenceWindow.Clear(); peerVisibility.Clear(); presenceSequence = 0; nextPresence = 0; observedDown = false; observedDownAttempt = "";
    }
    private static bool PeerCocoonVisible(Component? avatar, string scene) => avatar != null
        && CocoonRules.Visible((bool)(Value(avatar, "KnockedDown") ?? false), (bool)(Value(avatar, "ReviveHidden") ?? false), (string?)Value(avatar, "mapName") == scene);
    private static void ApplyPeerCocoon(PeerVisual visual, string scene)
    {
        var cocoon = visual.Avatar == null ? null : Value(visual.Avatar, "cocoon") as Component;
        if (cocoon == null) return; // XvX creates this child a few seconds late.
        if (visual.Cocoon != cocoon)
        {
            RestorePeerCocoon(visual);
            visual.Cocoon = cocoon;
            visual.CocoonRenderers = cocoon.GetComponentsInChildren<Renderer>(true);
            visual.CocoonColliders = cocoon.GetComponentsInChildren<Collider2D>(true);
            visual.OriginalRenderers = Array.ConvertAll(visual.CocoonRenderers, r => r.enabled);
            visual.OriginalColliders = Array.ConvertAll(visual.CocoonColliders, c => c.enabled);
        }
        bool show = PeerCocoonVisible(visual.Avatar, scene);
        cocoon.transform.localPosition = show ? new Vector3(0, 0, -0.004f) : new Vector3(0, 1000, 0);
        for (int i = 0; i < visual.CocoonRenderers.Length; i++)
            if (visual.CocoonRenderers[i] != null) visual.CocoonRenderers[i].enabled = show && visual.OriginalRenderers[i];
        for (int i = 0; i < visual.CocoonColliders.Length; i++)
            if (visual.CocoonColliders[i] != null) visual.CocoonColliders[i].enabled = show && visual.OriginalColliders[i];
    }
    private static void RestorePeerCocoon(PeerVisual visual)
    {
        for (int i = 0; i < visual.CocoonRenderers.Length; i++)
            if (visual.CocoonRenderers[i] != null) visual.CocoonRenderers[i].enabled = visual.OriginalRenderers[i];
        for (int i = 0; i < visual.CocoonColliders.Length; i++)
            if (visual.CocoonColliders[i] != null) visual.CocoonColliders[i].enabled = visual.OriginalColliders[i];
    }
    private static bool AllowRemoteCocoonHit(Component __instance, ref IHitResponder.HitResponse __result)
    {
        if (!Self.Active) return true;
        var dummy = __instance.GetComponent(T("SilksongMultiplayer.Dummy"));
        if (dummy == null || !(bool)(Value(dummy, "cocoon") ?? false)) return true;
        var avatar = __instance.GetComponentInParent(T("SilksongMultiplayer.PlayerAvatar"));
        if (avatar == null || PeerCocoonVisible(avatar, Scene)) return true;
        // Stop before native HealthManager hit/resource presentation as well
        // as Dummy's network request. A stale cocoon cannot farm silk.
        __result = IHitResponder.Response.None; return false;
    }
}
