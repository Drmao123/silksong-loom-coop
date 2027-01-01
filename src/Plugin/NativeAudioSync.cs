using System;
using System.Collections.Generic;
using System.Linq;
using HutongGames.PlayMaker;
using HutongGames.PlayMaker.Actions;
using LoomCoop.Core;
using Newtonsoft.Json.Linq;
using UnityEngine.Audio;

namespace LoomCoop;

public sealed partial class Bridge
{
    private readonly Dictionary<string, JObject> nativeAudioLatest = new();
    private readonly Dictionary<string, uint> nativeAudioReceived = new();
    private uint nativeAudioSequence;
    private float nextNativeAudio;
    private string? NativeAudioKey(Fsm fsm)
    {
        if (!Round || fsm.GameObject == null || !IsArenaObject(fsm.GameObject)) return null;
        if (GeometryBoss == "bell_eater" && fsm.Name == "Control" && fsm.GameObjectName == "Centipede Control"
            && NativeSceneMachine(fsm)) return "bell-master";
        if (GeometryBoss == "bell_eater" && fsm.Name == "Death Control"
            && (fsm.GameObjectName == "Giant Centipede Head" || fsm.GameObjectName == "Giant Centipede Butt")) return fsm.GameObjectName;
        if (EffigyRound && fsm.Name == "Summon Control" && EffigyMachine(fsm)) return "effigy-summon";
        return null;
    }
    private static bool NativeAudioAction(FsmStateAction __instance)
    {
        var self = Self;
        string? key = __instance.Fsm == null ? null : self.NativeAudioKey(__instance.Fsm);
        if (key == null || (self.mode != Phase.Loading && self.mode != Phase.Fighting)) return true;
        if (!self.Authority) { __instance.Finish(); return false; }
        // Godhome can prepend its own arena marker/end action. Address the
        // ordinal among this action type, not an unstable whole-state index.
        int index = Array.IndexOf(__instance.State.Actions.Where(a => a.GetType() == __instance.GetType()).ToArray(), __instance);
        if (index < 0 || index > 256 || self.nativeAudioSequence == uint.MaxValue) return true;
        string type = __instance is ApplyMusicCue ? "music" : "snapshot";
        var packet = new JObject { ["kind"] = "native-audio", ["seq"] = ++self.nativeAudioSequence,
            ["key"] = key, ["state"] = __instance.State.Name, ["index"] = index, ["type"] = type };
        self.nativeAudioLatest[type] = packet; self.Send((JObject)packet.DeepClone());
        return true;
    }
    private PlayMakerFSM? ResolveNativeAudio(string key)
    {
        if (key == "effigy-summon" && EffigyRound && FindEffigy()) return effigyMachines["summon"];
        if (GeometryBoss != "bell_eater") return null;
        if (key == "bell-master" && FindNativeScene()) return nativeSceneMachines["Centipede Control::Control"];
        if (key != "Giant Centipede Head" && key != "Giant Centipede Butt") return null;
        return BossComponents().FirstOrDefault(c => c.gameObject.name == key)?.GetComponents<PlayMakerFSM>().FirstOrDefault(f => f.FsmName == "Death Control");
    }
    private void ReceiveNativeAudio(JObject packet)
    {
        string type = packet.Value<string>("type") ?? "", key = packet.Value<string>("key") ?? "", state = packet.Value<string>("state") ?? "";
        uint seq = packet.Value<uint>("seq"); int index = packet.Value<int>("index");
        if ((type != "music" && type != "snapshot") || seq == 0 || index < 0 || index > 256 || state.Length > 128
            || nativeAudioReceived.TryGetValue(type, out uint prior) && seq <= prior) return;
        if (mode == Phase.Loading)
        {
            if (!nativeAudioLatest.TryGetValue(type, out var old) || seq > old.Value<uint>("seq")) nativeAudioLatest[type] = (JObject)packet.DeepClone();
            return;
        }
        var machine = ResolveNativeAudio(key); var nativeState = machine?.FsmStates.FirstOrDefault(s => s.Name == state);
        var candidates = nativeState?.Actions.Where(a => type == "music" ? a is ApplyMusicCue : a is TransitionToAudioSnapshot).ToArray();
        if (candidates == null || index >= candidates.Length || !candidates[index].Enabled) return;
        var action = candidates[index];
        // Resolve only the original action's asset in this installed game.
        // No sound files are sent, replaced or recreated; Godhome's own audio
        // preference hooks and the user's mixer volume continue to apply.
        if (type == "music" && action is ApplyMusicCue music)
        {
            var cue = music.musicCue.Value as MusicCue;
            if (cue == null || GameManager.instance == null) return;
            GameManager.instance.AudioManager.ApplyMusicCue(cue, music.delayTime.Value, music.transitionTime.Value, false);
        }
        else if (type == "snapshot" && action is TransitionToAudioSnapshot snapshot && snapshot.snapshot.Value is AudioMixerSnapshot mixer)
            mixer.TransitionTo(snapshot.transitionTime.Value);
        else return;
        nativeAudioReceived[type] = seq;
        Logger.LogInfo("NATIVE AUDIO applied " + type + "; owner=" + key + "; state=" + state + "; seq=" + seq);
    }
    private void TickNativeAudio()
    {
        if (!Round || mode != Phase.Fighting) return;
        if (!Authority)
        {
            foreach (var item in nativeAudioLatest.ToArray())
            {
                ReceiveNativeAudio(item.Value);
                if (nativeAudioReceived.TryGetValue(item.Key, out uint received) && received >= item.Value.Value<uint>("seq")) nativeAudioLatest.Remove(item.Key);
            }
            return;
        }
        if (UnityEngine.Time.unscaledTime < nextNativeAudio) return;
        nextNativeAudio = UnityEngine.Time.unscaledTime + 1;
        foreach (var packet in nativeAudioLatest.Values) Send((JObject)packet.DeepClone());
    }
    private void ClearNativeAudio()
    { nativeAudioLatest.Clear(); nativeAudioReceived.Clear(); nativeAudioSequence = 0; nextNativeAudio = 0; }
}
