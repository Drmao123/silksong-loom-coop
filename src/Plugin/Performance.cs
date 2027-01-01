using UnityEngine;

namespace LoomCoop;

public sealed partial class Bridge
{
    private bool performanceLog;
    private int frameCount, slowFrames, stalls;
    private float frameSeconds, worstFrame, nextFrameLog;
    private void TickPerformance()
    {
        TickIoDiagnostics();
        if (!runtimeAllowed || !performanceLog) return;
        // Measure foreground gameplay only. Alt-tab and initial loading are
        // reported separately by the scene name and must not count as combat FPS.
        if (!Application.isFocused)
        { frameCount = slowFrames = stalls = 0; frameSeconds = worstFrame = 0; nextFrameLog = Time.unscaledTime + 10; return; }
        float delta = Time.unscaledDeltaTime;
        if (delta <= 0) return;
        frameCount++; frameSeconds += delta; worstFrame = Mathf.Max(worstFrame, delta);
        if (delta > 0.034f) slowFrames++;
        if (delta > 0.05f) stalls++;
        if (nextFrameLog == 0) nextFrameLog = Time.unscaledTime + 10;
        if (Time.unscaledTime < nextFrameLog) return;
        nextFrameLog = Time.unscaledTime + 10;
        Logger.LogInfo("PERF scene=" + Scene + "; focused=True; fps=" + (frameCount / frameSeconds).ToString("F1")
            + "; worstMs=" + (worstFrame * 1000).ToString("F1") + "; over34ms=" + slowFrames
            + "; over50ms=" + stalls + "; target=" + Application.targetFrameRate + "; vsync=" + QualitySettings.vSyncCount);
        frameCount = slowFrames = stalls = 0; frameSeconds = worstFrame = 0;
    }
}
