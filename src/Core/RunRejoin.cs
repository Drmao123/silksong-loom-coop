using System;
using System.Collections.Generic;
using System.Linq;

namespace LoomCoop.Core;

// Who may come back into a running gauntlet, and when. A player who lost the
// connection returns at a fight stage boundary; nobody is inserted mid-fight.
public static class RunRejoin
{
    // A player whose game keeps failing to load must not stall every later stage.
    public const int MaxFailures = 2;
    public static bool Allowed(IReadOnlyDictionary<ulong, int> failures, ulong player) =>
        !failures.TryGetValue(player, out int count) || count < MaxFailures;
    public static ulong[] Waiting(ulong[] original, ulong[] active, IReadOnlyDictionary<ulong, int> failures) =>
        original.Where(player => !active.Contains(player) && Allowed(failures, player)).ToArray();
    public static ulong[] Returning(ulong[] original, ulong[] active, IReadOnlyDictionary<ulong, int> failures, int index, bool rest,
        Func<ulong, bool> readyInLobby) => index == 0 || rest ? Array.Empty<ulong>()
            : Waiting(original, active, failures).Where(readyInLobby).ToArray();
    public static bool CanContinue(Phase phase, bool run, int index) => phase == Phase.Fighting || phase == Phase.Rest
        || run && index > 0 && (phase == Phase.Preparing || phase == Phase.Loading);
    public static bool ValidStage(ulong[] original, ulong[] active, ulong[] returning, ulong host, int index, bool rest) =>
        PartyHealth.ValidRoster(original, host) && PartyHealth.ValidRoster(active, host) && active.All(original.Contains)
        && (index > 0 || active.Length == original.Length)
        && (returning.Length == 0 || index > 0 && !rest && returning.Distinct().Count() == returning.Length
            && !returning.Contains(host) && returning.All(active.Contains));
}
