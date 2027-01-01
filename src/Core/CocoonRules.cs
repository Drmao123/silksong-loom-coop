namespace LoomCoop.Core;

public static class CocoonRules
{
    public static bool Visible(bool down, bool hidden, bool sameScene) => down && !hidden && sameScene;
    // Chat input is independent of movement, health and revival eligibility.
    public static bool CanChat(bool down, bool enabled, bool inRoom, bool playing, bool transitioning, bool modal) =>
        down && enabled && inRoom && playing && !transitioning && !modal;
}
