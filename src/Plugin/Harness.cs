using System;
using HarmonyLib;
using LoomCoop.Core;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LoomCoop;

public sealed partial class Bridge
{
    private bool autoStarted, autoWon, autoComplete;
    private float autoAt;
    private void TickHarness()
    {
        if (!localHarness || !autoHarness) return;
        if (mode == Phase.Lobby && State == "Lobby" && !autoStarted)
        {
            if (autoAt == 0) autoAt = Time.unscaledTime + 15;
            if (Time.unscaledTime >= autoAt)
            {
                autoStarted = true; autoAt = 0;
                Logger.LogInfo("LOCAL V02 SIMULATION: preparing arena and synthetic loading barrier");
                Prepare(Call("Godhome.BossCatalog", "Find", "moss_mother")!, 0, null);
            }
        }
        if (mode == Phase.Fighting && State == "Fight" && !autoWon)
        {
            if (autoAt == 0) autoAt = Time.unscaledTime + 8;
            if (Time.unscaledTime >= autoAt)
            {
                autoWon = true; autoAt = Time.unscaledTime + 3;
                InvokeController("MarkAssisted", "local v02 flow simulation");
                InvokeController("OnWin", "simulated win, not an actual multiplayer kill");
                Logger.LogInfo("LOCAL V02 SIMULATION: assisted win; production clears must remain unchanged");
            }
        }
        if (State == "Won" && autoWon && !autoComplete && Time.unscaledTime >= autoAt)
        { autoComplete = true; InvokeController("OnArenaComplete"); }
    }
    private void OnGUI()
    {
        if (!runtimeAllowed) return;
        DrawBossRequests();
        object? menu = Prop("SilksongMultiplayer.MultiplayerMenu", "Instance");
        bool open = menu != null && (bool)(Value(menu, "isOpen") ?? false);
        if (!open && !Active) return;
        var matrix = GUI.matrix; bool enabled = GUI.enabled;
        GUI.enabled = true; float scale = Mathf.Max(1, Screen.height / 900f);
        GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1));
        GUILayout.BeginArea(new Rect(16, 16, 530, coopRun == null ? 190 : 270), GUI.skin.box);
        GUILayout.Label("联机织忆圣所 " + Version + " · 多人，自适应人数");
        if (open) GUILayout.Label("在世界栏点击「新建圣所」创建专用世界");
        GUILayout.Label(status);
        if (Active) GUILayout.Label("模式 " + mode + " · 记录版本 " + recordStore?.Data.Revision);
        if (Active && roster.Length > 0) GUILayout.Label("本场 " + roster.Length + " 人 · 房间 Boss 血量 ×" + command?.Value<float>("healthScale") + "（开战时确定）");
        if (localHarness) GUILayout.Label("单角色模拟，禁止用于真实联机测试");
        if (Active && coopRun != null)
        {
            GUILayout.Label("连战 " + coopRun.Pantheon + " · 第" + (RunIndex + 1) + "/" + coopRun.Bosses.Length + "场 · 连战记录版本 " + runRecordStore?.Data.Revision);
            if (coopRun.Players.Length > coopRun.Active.Length) GUILayout.Label("掉线 " + (coopRun.Players.Length - coopRun.Active.Length) + " 人，重新连上后在下一场自动归队");
            if (mode == Phase.Rest && State == "Rest" && !coopRun.RestReady && GUILayout.Button("休息完成，准备继续")) RequestRestReady();
            if (mode == Phase.Rest && coopRun.RestReady) GUILayout.Label("已准备，等待全员继续");
        }
        if (Active && Round && GUILayout.Button("取消本场并返回大厅"))
        { if (Authority) Abort("房主取消挑战"); else Send(new Newtonsoft.Json.Linq.JObject { ["kind"] = "abort-request" }); }
        GUILayout.EndArea(); GUI.matrix = matrix; GUI.enabled = enabled;
    }
}
