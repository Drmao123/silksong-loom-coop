using LoomCoop.Core;

namespace LoomCoop;

public sealed partial class Bridge
{
    private void PatchGodhomeCompat()
    {
        Patch("Godhome.Arena", "MarkFatal", nameof(AllowArenaFatal));
        Patch("Godhome.UpdateNotice", "Show", nameof(SkipGodhomeUpdateNotice));
    }
    // A client boss follows host frames and may already be past the state that a
    // required Godhome entry step waits for. That is not a broken arena.
    private static bool AllowArenaFatal(string __1) => !(Self.Round && !Self.Authority && Self.mode == Phase.Fighting
        && __1.Contains("required enter step"));
    // This bundle pins one exact Godhome build; updating it alone would only make
    // the player's version signature differ from the rest of the room.
    private static bool SkipGodhomeUpdateNotice() => false;
}
