namespace LoomCoop.Core;

public static class NativeBossFlow
{
    public static bool CloverFinalEvent(string scene,string actor,string fsm,string state) =>
        scene=="Clover_10" && actor=="Boss Scene" && fsm=="Scene End" && state=="Exit Memory";
    public static bool CloverTerminal(string masterState, int killed) => masterState == "End" && killed >= 2;
    public static bool DancerTerminal(string boss, string masterState, int killed, string sequenceState) =>
        boss == "cogwork_dancers" && masterState == "End" && killed >= 2 && sequenceState == "Wait";
    // The fourth extraction replaces the body with a husk while HP is still
    // positive and never calls HealthManager.Die.
    public static bool ExtractionKill(string boss, string actor, string fsm, string state) =>
        boss == "plasmified_zango" && actor == "Blue Assistant" && fsm == "Control" && state == "Extract Kill";
    public static bool InitializingGurr(string state) => state == "Init" || state == "Set HPs" || state == "Pos Choice" || state == "Pos 1" || state == "Pos 2";
    public static bool TimedProjectileController(string boss, string actor, string fsm) =>
        boss == "bell_eater" && fsm == "Control" && (actor == "Giant Centipede Head" || actor == "Giant Centipede Butt")
        || boss == "lace_2" && actor == "Lace Boss2 New" && fsm == "Control"
        || boss == "grand_mother_silk" && actor == "Silk Boss" && fsm == "Control";
    public static bool DecisionActor(string boss, string actor) => boss == "nyleth" && actor == "Flower Queen Boss"
        || boss == "bell_eater" && (actor == "Giant Centipede Head" || actor == "Giant Centipede Butt")
        || boss == "pinstress" && actor == "Pinstress Boss" || boss == "lace_2" && actor == "Lace Boss2 New";
}
