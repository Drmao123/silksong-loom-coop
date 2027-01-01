using System;
using UnityEngine;

namespace LoomCoop;

public sealed partial class Bridge
{
    private void RunLostLaceRegression()
    {
        var root = new GameObject("LoomCoop_inactive_LostLace_warp_probe"); root.SetActive(false);
        try
        {
            var avatar = root.AddComponent(T("SilksongMultiplayer.EnemyAvatar"));
            root.transform.position = new Vector3(8, 7, 0);
            var destination = new Vector3(48, 7, 0);
            ApplyLostLacePosition(avatar, destination, true);
            var saved = (Vector3)Value(avatar, "savedPosition")!;
            var target = (Vector3)Value(avatar, "targetPosition")!;
            if (root.transform.position != destination || saved != destination || target != destination
                || (float)Value(avatar, "movingProgress")! != 1 || Vector3.Lerp(saved, target, 0.5f) != destination)
                throw new InvalidOperationException("Warp left a collision-bearing interpolation segment");
            var ordinaryTarget = new Vector3(50, 7, 0);
            ApplyLostLacePosition(avatar, ordinaryTarget, false);
            if (root.transform.position != destination || (Vector3)Value(avatar, "savedPosition")! != destination
                || (Vector3)Value(avatar, "targetPosition")! != ordinaryTarget || (float)Value(avatar, "movingProgress")! != 0)
                throw new InvalidOperationException("Ordinary movement lost native interpolation");
            ApplyLostLacePosition(avatar, new Vector3(12, 7, 0), true);
            if ((Vector3)Value(avatar, "savedPosition")! != (Vector3)Value(avatar, "targetPosition")!)
                throw new InvalidOperationException("Repeated warp retained an old path");
            Logger.LogInfo("LOST LACE REGRESSION native inactive EnemyAvatar: PASS; warp collapses saved/target/actual pose; mid-path absent; ordinary movement retains native interpolation; repeated warp safe; no hero/world/network modified");
        }
        finally { UnityEngine.Object.Destroy(root); }
    }
}
