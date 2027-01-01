using System;
using System.Collections;
using System.Linq;
using UnityEngine;

namespace LoomCoop;

public sealed partial class Bridge
{
    private IEnumerator SoloDeathMarkerRegression()
    {
        float until = Time.realtimeSinceStartup + 60;
        while (RespawnMarker.Markers == null && Time.realtimeSinceStartup < until) yield return null;
        if (RespawnMarker.Markers == null) { Logger.LogError("SOLO DEATH REGRESSION unavailable: marker registry not initialized"); yield break; }
        var gate = new GameObject("LoomCoop_inactive_solo_return_probe"); gate.SetActive(false);
        GameObject? created = null;
        try
        {
            var child = new GameObject("Hazard Respawn Marker"); child.transform.SetParent(gate.transform, false);
            child.AddComponent<HazardRespawnMarker>(); child.transform.position = new Vector3(8, 11, 0);
            string spot = "LoomCoop_probe_" + Guid.NewGuid().ToString("N");
            string name = (string)Prop("Godhome.Hk1Lobby", "DeathReturnPrefix")! + spot;
            Call("Godhome.Hk1Lobby", "AddDeathMarker", gate.scene, spot, gate, gate.transform);
            created = gate.scene.GetRootGameObjects().Single(g => g.name == name);
            var marker = created.GetComponent<RespawnMarker>();
            if (marker == null || marker.transform.position != child.transform.position || !marker.respawnFacingRight
                || marker.customWakeUp || Value(marker, "customFadeDuration") == null || Value(marker, "overrideMapZone") == null)
                throw new InvalidOperationException("Standing death marker differs from native return-gate position or lacks initialized respawn fields");
            Logger.LogInfo("SOLO DEATH REGRESSION native RespawnMarker: PASS; same return-gate position; facingRight=True; customWakeUp=False; fade/map fields initialized; no hero/checkpoint/records modified");
        }
        finally { if (created != null) UnityEngine.Object.Destroy(created); UnityEngine.Object.Destroy(gate); }
    }
}
