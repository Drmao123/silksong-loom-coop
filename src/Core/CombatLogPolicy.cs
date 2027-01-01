using System;

namespace LoomCoop.Core;

public static class CombatLogPolicy
{
    // Only known per-hit/per-FSM XvX informational strings. Warnings/errors
    // use different Unity methods and never pass through this filter.
    public static bool Repetitive(string text) => text != null && (
        text.StartsWith("已找到boss，activeInHierarchy=", StringComparison.Ordinal)
        || (text.StartsWith("SetState(", StringComparison.Ordinal) && text.Contains("调用完毕，切换后状态="))
        || text.StartsWith("发送状态: Boss=", StringComparison.Ordinal)
        || text.StartsWith("收到Boss状态: Boss=", StringComparison.Ordinal)
        || (text.StartsWith("attack type: ", StringComparison.Ordinal) && text.Contains(" Damage: ")));
}
