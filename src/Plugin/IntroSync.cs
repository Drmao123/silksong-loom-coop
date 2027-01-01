using System;
using System.Collections;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using HutongGames.PlayMaker;
using LoomCoop.Core;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LoomCoop;

public sealed partial class Bridge
{
    private IntroProgress? introProgress;
    private PlayMakerFSM? introShrine, introBoss;
    private HeroController? introHero;
    private object? introBlocker;
    private bool introReleased, sentLand, sentIntroEnd, landDelivered;
    private uint introSequence;
    private float introUntil, nextIntroSend, nextIntroScan;

    private static void VerifyIntroBindings()
    {
        if (AccessTools.Field(T("Godhome.ArenaIntroInput"), "held") == null
            || AccessTools.Field(T("SilksongMultiplayer.ControlRescue"), "stuckSince") == null
            || AccessTools.Method(T("Godhome.Arena"), "MarkStarted", new[] { T("Godhome.BossDef"), typeof(string), typeof(int) }) == null
            || AccessTools.Method(T("Godhome.ModeController"), "RestoreHud", new[] { typeof(string) }) == null)
            throw new MissingMemberException("Unsupported intro/control-rescue API");
    }

    private void BeginIntro()
    {
        ReleaseIntro();
        if (command?.Value<string>("boss") != "first_sinner") return;
        introProgress = new IntroProgress(attempt, sessionHost);
        introBlocker = new object(); introReleased = sentLand = sentIntroEnd = landDelivered = false;
        introSequence = 0; nextIntroSend = nextIntroScan = 0; introUntil = Time.unscaledTime + 90;
    }
    private void ReleaseIntro()
    {
        if (introHero != null && introBlocker != null) introHero.RemoveInputBlocker(introBlocker);
        introHero = null; introBlocker = null; introProgress = null; introShrine = introBoss = null;
    }
    private static bool AllowControlRescue(MethodBase? __originalMethod = null)
    {
        if (Self.Round && __originalMethod?.Name == "Manual")
            Self.status = "联机挑战中 F5 不跳过倒地或过场；异常时请取消本场返回大厅";
        // XvX's generic ten-second/F5 rescue removes every non-chat blocker,
        // including legitimate cutscene locks, without restoring invincibility
        // or HUD. Only suspend it while this adapter owns the transition/intro.
        bool waiting = Self.Active && (Self.Round || Self.realtimeMenuOpen || (PlayerData.instance?.isInventoryOpen ?? false)
            || (Self.Round && (Self.mode == Phase.Preparing || Self.mode == Phase.Loading || Self.mode == Phase.Returning
                || (Self.introProgress != null && !Self.introReleased))));
        if (!waiting) return true;
        AccessTools.Field(T("SilksongMultiplayer.ControlRescue"), "stuckSince").SetValue(null, -1f);
        return false;
    }
    private void FindIntroFsms()
    {
        if (Time.unscaledTime < nextIntroScan) return;
        nextIntroScan = Time.unscaledTime + 0.25f;
        if (introShrine == null)
        {
            var shrine = GameObject.Find("Shrine First Weaver");
            if (shrine != null && shrine.scene.name == arenaScene)
                introShrine = shrine.GetComponents<PlayMakerFSM>().FirstOrDefault(f => f.FsmName == "Inspection");
        }
        if (introBoss == null)
        {
            var boss = BossComponents().FirstOrDefault(c => c.gameObject.name == "First Weaver");
            if (boss != null) introBoss = boss.GetComponents<PlayMakerFSM>().FirstOrDefault(f => f.FsmName == "Control");
        }
    }
    private static bool IntroInputHeld()
    {
        var held = (IEnumerable)AccessTools.Field(T("Godhome.ArenaIntroInput"), "held").GetValue(null);
        return held.Cast<object>().Any();
    }
    private void TickIntro()
    {
        if (!Round || introProgress == null || Scene != arenaScene || State != "Fight") return;
        FindIntroFsms();
        if (!Authority && !introReleased && HeroController.SilentInstance is HeroController hero && hero != null)
        {
            if (introHero != hero && introHero != null && introBlocker != null) introHero.RemoveInputBlocker(introBlocker);
            introHero = hero; hero.AddInputBlocker(introBlocker!);
        }
        if (mode != Phase.Fighting) return;
        string shrineState = introShrine == null ? "" : introShrine.ActiveStateName;
        string bossState = introBoss == null ? "" : introBoss.ActiveStateName;
        bool shrineDone = shrineState == "Set Respawn";
        if (Authority)
        {
            bool landed = sentLand || shrineDone || (bool)(Prop("Godhome.Arena", "Started") ?? false);
            bool finished = sentIntroEnd || (landed && shrineDone && !IntroInputHeld() && (bossState == "First Idle" || bossState == "Idle"));
            if (Time.unscaledTime >= nextIntroSend || landed != sentLand || finished != sentIntroEnd)
            {
                if (landed != sentLand || finished != sentIntroEnd)
                    Logger.LogInfo("INTRO host: landed=" + landed + "; finished=" + finished + "; shrine=" + shrineState + "; boss=" + bossState + "; attempt=" + attempt);
                nextIntroSend = Time.unscaledTime + 0.5f; sentLand = landed; sentIntroEnd = finished;
                introProgress.Accept(attempt, sessionHost, ++introSequence, landed, finished);
                Send(new JObject { ["kind"] = "intro", ["scene"] = arenaScene, ["seq"] = introSequence, ["landed"] = landed, ["finished"] = finished });
            }
            introReleased = finished;
        }
        else if (!introReleased)
        {
            if (introProgress.Landed && !landDelivered && shrineState == "Shoot Down" && introShrine != null)
            {
                // Client interpolation may never cross CheckYPosition's 11.2
                // threshold. Consume the original LAND transition, including
                // its native isInvincible=false cleanup, rather than deleting
                // locks or changing player flags indiscriminately.
                introShrine.Fsm.Event("LAND");
                landDelivered = true;
                Logger.LogInfo("INTRO client: authoritative LAND delivered to Shrine First Weaver; attempt=" + attempt);
            }
            shrineDone = introShrine != null && introShrine.ActiveStateName == "Set Respawn";
            if (introProgress.CanRelease(shrineDone, IntroInputHeld()))
            {
                if (!(bool)(Prop("Godhome.Arena", "Started") ?? false))
                    Call("Godhome.Arena", "MarkStarted", Call("Godhome.BossCatalog", "Find", "first_sinner"), "coop host confirmed intro", 0);
                // Shrine Look Back stops animation control. Return only this
                // cinematic's own state; do not clear other mods' blockers.
                if (introHero != null)
                {
                    introHero.StartAnimationControl();
                    if (introBlocker != null) introHero.RemoveInputBlocker(introBlocker);
                }
                Call("Godhome.ModeController", "RestoreHud", "coop First Sinner intro completed");
                introReleased = true;
                Logger.LogInfo("INTRO client: native shrine cleanup complete; invincible=" + PlayerData.instance.isInvincible
                    + "; godhomeLocks=" + IntroInputHeld() + "; HUD restore requested; attempt=" + attempt);
            }
        }
        if (!introReleased && Time.unscaledTime > introUntil)
        {
            introUntil = float.PositiveInfinity;
            if (Authority) Abort("原初罪者开场同步超时，本场取消且不记通关");
            else { Send(new JObject { ["kind"] = "abort-request" }); status = "开场同步超时，已请求安全返回大厅"; }
        }
    }
}
