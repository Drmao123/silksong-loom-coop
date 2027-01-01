using System;
using UnityEngine;

namespace LoomCoop;

public sealed partial class Bridge
{
    private void RunCocoonRegression()
    {
        var root = new GameObject("LoomCoop_inactive_remote_cocoon_probe"); root.SetActive(false);
        PeerVisual? visual = null;
        try
        {
            var avatar = root.AddComponent(T("SilksongMultiplayer.PlayerAvatar"));
            Set(avatar, "mapName", "LoomCoop_probe_lobby");
            visual = new PeerVisual { Avatar = avatar };
            ApplyPeerCocoon(visual, "LoomCoop_probe_lobby"); // Child can arrive late.
            var child = new GameObject("cocoon"); child.transform.SetParent(root.transform, false);
            var dummy = child.AddComponent(T("SilksongMultiplayer.Dummy"));
            Set(dummy, "cocoon", true); Set(avatar, "cocoon", dummy);
            var renderer = child.AddComponent<SpriteRenderer>();
            var collider = child.AddComponent<BoxCollider2D>();
            var disabledChild = new GameObject("originally_disabled"); disabledChild.transform.SetParent(child.transform, false);
            var disabledCollider = disabledChild.AddComponent<BoxCollider2D>(); disabledCollider.enabled = false;
            void Assert(bool down, bool hidden, string scene, bool expected)
            {
                Set(avatar, "KnockedDown", down); Set(avatar, "ReviveHidden", hidden);
                ApplyPeerCocoon(visual, scene);
                if (renderer.enabled != expected || collider.enabled != expected || disabledCollider.enabled
                    || (child.transform.localPosition.y == 0) != expected || PeerCocoonVisible(avatar, scene) != expected)
                    throw new InvalidOperationException("Remote cocoon visual/collider did not match current player presence");
            }
            Assert(false, false, "LoomCoop_probe_lobby", false); // Stale body after wipe.
            Assert(true, false, "LoomCoop_probe_lobby", true);   // Real new knockdown still revivable.
            Assert(true, true, "LoomCoop_probe_lobby", false);   // Exhausted observer has no farmable shell.
            Assert(true, false, "LoomCoop_probe_other", false);
            Assert(true, false, "LoomCoop_probe_lobby", true);
            Assert(false, false, "LoomCoop_probe_lobby", false); // Repeated wipe/return.
            RestorePeerCocoon(visual);
            if (!renderer.enabled || !collider.enabled || disabledCollider.enabled)
                throw new InvalidOperationException("Cocoon cleanup changed another component's original enable flag");
            Logger.LogInfo("COCOON REGRESSION native inactive avatar: PASS; late child, wipe, new down, exhausted, other scene, repeated return and original collider masks; no network/world/hero modified");
        }
        finally { if (visual != null) RestorePeerCocoon(visual); UnityEngine.Object.Destroy(root); }
    }
}
