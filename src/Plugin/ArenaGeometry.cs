using System;
using System.Collections.Generic;
using System.Linq;
using HutongGames.PlayMaker;
using LoomCoop.Core;
using Newtonsoft.Json.Linq;
using Steamworks;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace LoomCoop;

public sealed partial class Bridge
{
    private sealed class GeometryNode
    {
        public Transform Transform = null!;
        public Collider2D[] Colliders = Array.Empty<Collider2D>();
        public Renderer[] Renderers = Array.Empty<Renderer>();
        public tk2dBaseSprite? Sprite;
        public Animator? Animator;
        public PlayMakerFSM? EffectMachine;
        public ArenaPoseNode? Target;
        public Vector3 FromPosition, FromScale;
        public Quaternion FromRotation;
    }
    private readonly Dictionary<string, GeometryNode> geometryNodes = new(StringComparer.Ordinal);
    private readonly HashSet<GameObject> geometryScope = new();
    private readonly Dictionary<Rigidbody2D, float> geometryGravity = new();
    private readonly Dictionary<Rigidbody2D, bool> judgeChainSimulation = new();
    private readonly Dictionary<Animator, bool> geometryAnimators = new();
    private readonly ArenaPoseWindow geometryWindow = new();
    private Transform? geometryRoot;
    private float nextGeometryScan, nextGeometrySend, geometryReceivedAt, geometryBlendAt, geometryAwaitUntil;
    private uint geometrySequence;
    private bool geometryReceived, geometryWarning;
    private Fsm? geometryApplying;
    private string geometryEntry = "";
    private bool geometryEntryPending;
    private string GeometryBoss => command?.Value<string>("boss") ?? "";
    private bool BellGeometry => Round && GeometryBoss == "bell_eater";
    private bool RigidGeometry => BellGeometry || (Round && (GeometryBoss == "plasmalax" || GeometryBoss == "lace_2" || GeometryBoss == "grand_mother_silk"));
    private bool FollowArenaGeometry => Round && !Authority && mode == Phase.Fighting && geometryReceived;
    private bool GeometryObject(GameObject obj)
    {
        return obj != null && IsArenaObject(obj) && geometryScope.Contains(obj);
    }
    private bool GeometryMachine(Fsm fsm)
    {
        if (fsm.GameObject == null || !IsArenaObject(fsm.GameObject)) return false;
        if (BellGeometry && fsm.GameObject.name == "Centipede Control" && fsm.Name == "Control") return true;
        if (GeometryObject(fsm.GameObject) && ((GeometryBoss == "tormented_trobbio" || GeometryBoss == "great_conchflies") && fsm.Name == "BG Control"
            || GeometryBoss == "pinstress" && fsm.Name == "Effect Control")) return true;
        // Local player collision/recoil/grab FSMs still run. Only the scene's
        // autonomous movement/geometry controllers are held.
        return GeometryObject(fsm.GameObject) && (fsm.Name == "Control" || fsm.Name == "Shift" || fsm.Name == "centipede_boss_seg");
    }
    private static bool AllowGeometrySway(Component __instance) => !(Self.FollowArenaGeometry && Self.GeometryBoss == "plasmalax"
        && Self.GeometryObject(__instance.gameObject));
    private static bool AllowGeometryAnimation(Component __instance) => !(Self.FollowArenaGeometry && Self.GeometryObject(__instance.gameObject));
    private bool FindArenaGeometry()
    {
        if (geometryRoot != null && geometryNodes.Count > 0) return true;
        if (Time.unscaledTime < nextGeometryScan) return false;
        nextGeometryScan = Time.unscaledTime + 1;
        string sceneName = BossCompatibility.Scene(GeometryBoss);
        var scene = SceneManager.GetSceneByName(sceneName);
        if (sceneName.Length == 0 || !scene.IsValid() || !scene.isLoaded) return false;
        string[] container = BossCompatibility.Container(GeometryBoss).Split('/');
        var roots = scene.GetRootGameObjects().Where(g => g.name == container[0]).Take(2).ToArray();
        var bossRoot = GeometryBoss == "last_judge"
            ? BossComponents().FirstOrDefault(c => c.gameObject.name == "Last Judge")?.transform
            : roots.Length != 1 ? null : container.Length == 1 ? roots[0].transform : roots[0].transform.Find(string.Join("/", container.Skip(1)));
        if (bossRoot == null) return false;
        var selected = new HashSet<Transform>();
        geometryScope.Clear();
        foreach (string name in BossCompatibility.GeometryRoots(GeometryBoss))
        {
            var group = bossRoot.Find(name);
            if (group == null) return false;
            selected.Add(group);
            foreach (var node in group.GetComponentsInChildren<Transform>(true))
            {
                string? nodePath = RelativeDecisionPath(bossRoot, node);
                if (!BossCompatibility.GeometryPath(GeometryBoss, nodePath)) continue;
                geometryScope.Add(node.gameObject);
                bool visible = node.GetComponent<tk2dBaseSprite>() != null
                    || node.GetComponents<Renderer>().Any(r => r.GetType().Name != "ParticleSystemRenderer");
                if (!visible && node.GetComponent<Collider2D>() == null && node.GetComponent<Rigidbody2D>() == null) continue;
                var part = node;
                while (part != null && part != bossRoot) { selected.Add(part); part = part.parent; }
            }
        }
        if (selected.Count == 0 || selected.Count > 384) throw new InvalidOperationException("Unsupported arena geometry size");
        geometryNodes.Clear();
        foreach (var transform in selected.OrderBy(t => RelativeGeometryPath(bossRoot, t).Count(c => c == '/')).ThenBy(t => RelativeGeometryPath(bossRoot, t), StringComparer.Ordinal))
        {
            string path = RelativeGeometryPath(bossRoot, transform);
            if (!BossCompatibility.GeometryPath(GeometryBoss, path) || geometryNodes.ContainsKey(path)) throw new InvalidOperationException("Ambiguous arena geometry path");
            var node = new GeometryNode { Transform = transform, Colliders = transform.GetComponents<Collider2D>(),
                Renderers = transform.GetComponents<Renderer>(), Sprite = transform.GetComponent<tk2dBaseSprite>(), Animator = transform.GetComponent<Animator>() };
            if (GeometryBoss == "pinstress" && path == "Charge Effect")
                node.EffectMachine = transform.GetComponents<PlayMakerFSM>().FirstOrDefault(f => f.FsmName == "Effect Control");
            if (node.Colliders.Length > 8 || node.Renderers.Length > 8) throw new InvalidOperationException("Unsupported arena geometry component layout");
            geometryNodes.Add(path, node);
        }
        geometryRoot = bossRoot;
        Logger.LogInfo("ARENA GEOMETRY cached boss=" + GeometryBoss + "; nodes=" + geometryNodes.Count + "; authority=" + Authority);
        return true;
    }
    private static string RelativeGeometryPath(Transform root, Transform node)
    {
        var parts = new List<string>();
        while (node != root && node != null)
        {
            int ordinal = 0, count = 0;
            foreach (Transform sibling in node.parent)
            {
                if (sibling.name != node.name) continue;
                if (sibling == node) ordinal = count;
                count++;
            }
            parts.Add(count > 1 ? node.name + "{" + ordinal + "}" : node.name);
            node = node.parent;
        }
        if (node != root) throw new InvalidOperationException("Geometry node outside boss root");
        parts.Reverse(); return string.Join("/", parts);
    }
    private static float[] Coordinates(Vector3 v) => new[] { v.x, v.y, v.z };
    private static Vector3 Coordinates(float[] v) => new(v[0], v[1], v[2]);
    private static int EnabledMask<T>(T[] components, Func<T, bool> enabled)
    { int mask = 0; for (int i = 0; i < components.Length; i++) if (enabled(components[i])) mask |= 1 << i; return mask; }
    private ArenaPoseNode CaptureGeometry(string path, GeometryNode node)
    {
        var transform = node.Transform; var sprite = node.Sprite;
        bool hasSprite = sprite != null && sprite.Collection != null;
        Color color = hasSprite ? sprite!.color : default;
        var animator = node.Animator;
        var animation = animator != null && animator.isActiveAndEnabled && animator.isInitialized && animator.runtimeAnimatorController != null
            ? animator.GetCurrentAnimatorStateInfo(0) : default;
        return new ArenaPoseNode { Path = path, Active = transform.gameObject.activeSelf,
            Position = Coordinates(transform.localPosition), Rotation = Coordinates(transform.localEulerAngles), Scale = Coordinates(transform.localScale),
            ColliderMask = EnabledMask(node.Colliders, c => c.enabled), RendererMask = EnabledMask(node.Renderers, r => r.enabled),
            Sprite = hasSprite ? sprite!.spriteId : -1, SpriteScale = hasSprite ? Coordinates(sprite!.scale) : null,
            Color = hasSprite ? new[] { color.r, color.g, color.b, color.a } : null,
            AnimatorHash = animation.fullPathHash, AnimatorTime = Mathf.Max(0, animation.normalizedTime),
            EffectState = node.EffectMachine?.ActiveStateName ?? "" };
    }
    private void TickArenaGeometry()
    {
        if (!Round || mode != Phase.Fighting || BossCompatibility.Scene(GeometryBoss).Length == 0) return;
        if (!Authority)
        {
            if (!geometryReceived && geometryAwaitUntil == 0) geometryAwaitUntil = Time.unscaledTime + 8;
            if ((geometryReceived && Time.unscaledTime - geometryReceivedAt > 3) || (!geometryReceived && Time.unscaledTime > geometryAwaitUntil))
            {
                if (GeometryBoss == "last_judge")
                { if(!geometryWarning){geometryWarning=true;Logger.LogWarning("JUDGE chain presentation sync unavailable; combat remains active");} return; }
                Send(new JObject { ["kind"] = "abort-request", ["reason"] = "geometry-timeout", ["boss"] = GeometryBoss }); BeginReturn("场地几何同步超时，本场取消且不记通关");
            }
            return;
        }
        if (localHarness || roster.Length < 2) return;
        if (Time.unscaledTime < nextGeometrySend || !FindArenaGeometry()) return;
        nextGeometrySend = Time.unscaledTime + 0.05f;
        if (geometrySequence == uint.MaxValue) { Abort("场地几何序号用尽"); return; }
        var frame = new ArenaPoseFrame { Boss = GeometryBoss, Scene = BossCompatibility.Scene(GeometryBoss), Sequence = ++geometrySequence,
            Nodes = geometryNodes.Select(p => CaptureGeometry(p.Key, p.Value)).ToArray() };
        // Full snapshots recover immediately after a lost pose packet. Keep
        // movement off the reliable control queue; no per-frame disk logs.
        Send(new JObject { ["kind"] = "arena-pose", ["packed"] = Convert.ToBase64String(ArenaPoseCodec.Encode(frame)) }, EP2PSend.k_EP2PSendUnreliable);
    }
    private void ReceiveArenaPose(JObject packet, ulong sender)
    {
        string? packed = packet.Value<string>("packed");
        if (packed == null || packed.Length > 180000) return;
        var frame = ArenaPoseCodec.Decode(Convert.FromBase64String(packed));
        if (frame == null || !FindArenaGeometry() || frame.Nodes == null || frame.Nodes.Length != geometryNodes.Count) return;
        // Validate the entire native layout before consuming a sequence or
        // touching any collider. Never partially apply a bad frame.
        foreach (var state in frame.Nodes)
        {
            if (state == null || !state.Valid(GeometryBoss) || !geometryNodes.TryGetValue(state.Path, out var node)
                || state.ColliderMask >= (1 << node.Colliders.Length) || state.RendererMask >= (1 << node.Renderers.Length)) return;
            if (state.Sprite >= 0 && (node.Sprite == null || node.Sprite.Collection == null
                || state.Sprite >= node.Sprite.Collection.inst.spriteDefinitions.Length)) return;
            if (state.AnimatorHash != 0 && (node.Animator == null || node.Animator.runtimeAnimatorController == null
                || node.Animator.isInitialized && !node.Animator.HasState(0, state.AnimatorHash))) return;
            if (state.EffectState.Length > 0 && (node.EffectMachine == null || !node.EffectMachine.FsmStates.Any(s => s.Name == state.EffectState))) return;
        }
        if (!geometryWindow.Accept(frame, GeometryBoss, sender, sessionHost)) return;
        foreach (var state in frame.Nodes)
        {
            var node = geometryNodes[state.Path];
            node.FromPosition = node.Transform.localPosition; node.FromRotation = node.Transform.localRotation; node.FromScale = node.Transform.localScale;
            node.Target = state;
        }
        geometryReceivedAt = geometryBlendAt = Time.unscaledTime;
        bool first = !geometryReceived; geometryReceived = true;
        if (RigidGeometry)
        {
            foreach (var node in geometryNodes.Values)
            {
                var body = node.Transform.GetComponent<Rigidbody2D>();
                if (body == null || geometryGravity.ContainsKey(body)) continue;
                geometryGravity.Add(body, body.gravityScale); body.gravityScale = 0;
                if (GeometryBoss == "last_judge") { judgeChainSimulation.Add(body,body.simulated); body.simulated=false; }
            }
        }
        ApplyArenaGeometry(first ? 1 : 0);
    }
    private void ApplyArenaGeometry(float fraction)
    {
        if (!FollowArenaGeometry) return;
        foreach (var node in geometryNodes.Values)
        {
            if (node.Transform == null || node.Target == null) continue;
            bool active = node.Target.Active;
            if (node.Transform.gameObject.activeSelf != active) node.Transform.gameObject.SetActive(active);
        }
        foreach (var node in geometryNodes.Values)
        {
            if (node.Transform == null || node.Target == null) continue;
            var state = node.Target; var transform = node.Transform;
            if (state.Active && state.EffectState.Length > 0 && node.EffectMachine != null
                && node.EffectMachine.ActiveStateName != state.EffectState)
            {
                geometryApplying = node.EffectMachine.Fsm; geometryEntry = state.EffectState; geometryEntryPending = true;
                try { node.EffectMachine.Fsm.SetState(state.EffectState); }
                finally { geometryApplying = null; geometryEntry = ""; geometryEntryPending = false; }
            }
            transform.localPosition = Vector3.Lerp(node.FromPosition, Coordinates(state.Position), fraction);
            transform.localRotation = Quaternion.Slerp(node.FromRotation, Quaternion.Euler(Coordinates(state.Rotation)), fraction);
            transform.localScale = Vector3.Lerp(node.FromScale, Coordinates(state.Scale), fraction);
            if (state.Sprite >= 0 && node.Sprite != null)
            {
                node.Sprite.spriteId = state.Sprite;
                Vector3 scale = Coordinates(state.SpriteScale!); if (node.Sprite.scale != scale) node.Sprite.scale = scale;
                var color = state.Color!; var tint = new Color(color[0], color[1], color[2], color[3]);
                if (node.Sprite.color != tint) node.Sprite.color = tint;
            }
            if (node.Animator != null)
            {
                if (!geometryAnimators.ContainsKey(node.Animator)) geometryAnimators.Add(node.Animator, node.Animator.enabled);
                node.Animator.enabled = false;
                if (state.AnimatorHash != 0 && node.Transform.gameObject.activeInHierarchy)
                {
                    if (!node.Animator.isInitialized)
                    { node.Animator.enabled = true; node.Animator.Rebind(); node.Animator.Update(0); node.Animator.enabled = false; }
                    node.Animator.Play(state.AnimatorHash, 0, state.AnimatorTime);
                    node.Animator.Update(0);
                }
            }
            for (int i = 0; i < node.Colliders.Length; i++)
            { bool enabled = (state.ColliderMask & (1 << i)) != 0; if (node.Colliders[i].enabled != enabled) node.Colliders[i].enabled = enabled; }
            for (int i = 0; i < node.Renderers.Length; i++)
            { bool enabled = (state.RendererMask & (1 << i)) != 0; if (node.Renderers[i].enabled != enabled) node.Renderers[i].enabled = enabled; }
        }
        foreach (var body in geometryGravity.Keys) if (body != null) { body.linearVelocity = Vector2.zero; body.angularVelocity = 0; }
    }
    private void FixedUpdate() => ApplyArenaGeometrySafely();
    private void LateUpdate() { ApplyArenaGeometrySafely(); ApplyCloverVisibility(); ApplyPeerVisibility(); }
    private void ApplyArenaGeometrySafely()
    {
        try { ApplyArenaGeometry(Mathf.Clamp01((Time.unscaledTime - geometryBlendAt) / 0.05f)); }
        catch (Exception e)
        {
            if (!geometryWarning) { geometryWarning = true; Logger.LogError("Arena geometry apply failed: " + e); }
            if (Round) { if (Authority) Abort("场地同步出错"); else { Send(new JObject { ["kind"] = "abort-request" }); BeginReturn("场地同步出错"); } }
        }
    }
    private void ClearArenaGeometry()
    {
        foreach(var pair in judgeChainSimulation) if(pair.Key!=null)pair.Key.simulated=pair.Value;
        judgeChainSimulation.Clear();
        foreach (var pair in geometryGravity) if (pair.Key != null) pair.Key.gravityScale = pair.Value;
        foreach (var pair in geometryAnimators) if (pair.Key != null) pair.Key.enabled = pair.Value;
        geometryAnimators.Clear();
        geometryGravity.Clear(); geometryNodes.Clear(); geometryScope.Clear(); geometryWindow.Clear(); geometryRoot = null;
        nextGeometryScan = nextGeometrySend = geometryReceivedAt = geometryBlendAt = geometryAwaitUntil = 0;
        geometrySequence = 0; geometryReceived = geometryWarning = false;
        geometryApplying = null; geometryEntry = ""; geometryEntryPending = false;
    }
    private bool AllowGeometryTransition(Fsm fsm, object? next)
    {
        if (ReferenceEquals(fsm, geometryApplying) && geometryEntryPending && next != null && (string?)Value(next, "Name") == geometryEntry)
        { geometryEntryPending = false; return true; }
        return RejectLocalTransition(fsm);
    }
}
