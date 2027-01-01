using System.Collections.Generic;

namespace LoomCoop.Core;

public sealed class DecisionWindow
{
    private readonly Dictionary<string, uint> latest = new();
    public bool Accept(string actor, uint sequence, ulong sender, ulong host)
    {
        if (sender == 0 || sender != host || (actor != "Dancer A" && actor != "Dancer B" && actor != "Flower Queen Boss"
            && actor != "Giant Centipede Head" && actor != "Giant Centipede Butt" && actor != "Pinstress Boss" && actor != "Lace Boss2 New") || sequence == 0
            || latest.TryGetValue(actor, out uint prior) && sequence <= prior) return false;
        latest[actor] = sequence; return true;
    }
    public void Clear() => latest.Clear();
}
