using System;
using Newtonsoft.Json.Linq;

namespace LoomCoop;

public sealed partial class Bridge
{
    private bool quittingToMenu;
    private static void PrepareMenuQuit(bool __0, ref Action<bool>? __1)
    {
        if (!Self.Active) return;
        bool willSave = __0;
        var callback = __1;
        // Keep Godhome's snapshot/save interceptors active until native saving
        // has completed. Clearing them before SaveGame would save arena flags.
        __1 = saved =>
        {
            if (!willSave || saved) Self.FinishCoopForMenu();
            callback?.Invoke(saved);
        };
    }
    private void FinishCoopForMenu()
    {
        if (quittingToMenu) return;
        if (Round && Authority) Send(new JObject { ["kind"] = "return", ["reason"] = "房主正在返回主菜单，本场取消" });
        quittingToMenu = true;
        ClearRealtimeMenu();
        ResetRound();
        // Native quit loads Quit_To_Menu before Menu_Title. Godhome otherwise
        // mistakes this temporary scene for a foreign arena, starts GoLobby,
        // and overlaps two Addressables Single loads indefinitely.
        try { InvokeController("ForceReset", "coop menu quit after native save callback"); }
        catch (Exception e) { Logger.LogError("Godhome quit cleanup failed; native quit will continue: " + e); }
        Logger.LogInfo("MENU QUIT snapshot save callback completed; coop arena released; no lobby transition scheduled");
    }
    private static bool AllowControllerDuringQuit()
    {
        if (!Self.quittingToMenu) return true;
        var gm = GameManager.SilentInstance;
        // Let native title cleanup run once the real menu is reached. Do not
        // reattach this godhome profile to a battle during the quit fade.
        return gm != null && gm.IsMenuScene();
    }
    private static bool AllowSceneDuringQuit() => !Self.quittingToMenu;
}
