using System;

namespace LoomCoop.Core;

public sealed class RunBattleClock
{
    public float Seconds { get; private set; }
    public void Tick(float delta, bool released, bool fighting)
    {
        if (float.IsNaN(delta) || float.IsInfinity(delta) || delta < 0) throw new ArgumentException("Invalid battle clock delta");
        if (released && fighting) Seconds += delta;
    }
}
