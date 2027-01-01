using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using LoomCoop.Core;
using UnityEngine;

namespace LoomCoop;

public sealed partial class Bridge
{
    private bool quietCombatLogs;
    private long suppressedLogCount;
    private float nextIoLog, lastIoAt;
    private IoCounters lastIo;
    private int lastGen0, lastGen2;
    private Process? diagnosticProcess;
    private bool ioUnavailable;
    [StructLayout(LayoutKind.Sequential)]
    private struct IoCounters
    {
        public ulong ReadOperations, WriteOperations, OtherOperations, ReadBytes, WriteBytes, OtherBytes;
    }
    [StructLayout(LayoutKind.Sequential)]
    private struct MemoryCounters
    {
        public uint Size, PageFaults;
        public UIntPtr PeakWorkingSet, WorkingSet, PeakPagedPool, PagedPool, PeakNonPagedPool, NonPagedPool, Pagefile, PeakPagefile, Private;
    }
    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetProcessIoCounters(IntPtr process, out IoCounters counters);
    [DllImport("psapi.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetProcessMemoryInfo(IntPtr process, ref MemoryCounters counters, uint size);
    private static bool CombatLog(object __0)
    {
        if (!Self.Active || !Self.quietCombatLogs || __0 is not string message || !CombatLogPolicy.Repetitive(message)) return true;
        Interlocked.Increment(ref Self.suppressedLogCount); return false;
    }
    private void TickIoDiagnostics()
    {
        if (!runtimeAllowed || !performanceLog || ioUnavailable || Time.unscaledTime < nextIoLog) return;
        nextIoLog = Time.unscaledTime + 10;
        try
        {
            diagnosticProcess ??= Process.GetCurrentProcess();
            if (!GetProcessIoCounters(diagnosticProcess.Handle, out var counters)) { ioUnavailable = true; return; }
            float now = Time.unscaledTime;
            if (lastIoAt > 0)
            {
                var memory = new MemoryCounters { Size = (uint)Marshal.SizeOf(typeof(MemoryCounters)) };
                bool memoryAvailable = GetProcessMemoryInfo(diagnosticProcess.Handle, ref memory, memory.Size);
                Logger.LogInfo("PERF IO scene=" + Scene + "; seconds=" + (now - lastIoAt).ToString("F1")
                    + "; scope=process_including_IPC"
                    + "; readKB=" + ((counters.ReadBytes - lastIo.ReadBytes) / 1024d).ToString("F1")
                    + "; writeKB=" + ((counters.WriteBytes - lastIo.WriteBytes) / 1024d).ToString("F1")
                    + "; writeOps=" + (counters.WriteOperations - lastIo.WriteOperations)
                    + "; workingMB=" + (memoryAvailable ? (memory.WorkingSet.ToUInt64() / 1048576d).ToString("F1") : "unavailable")
                    + "; privateMB=" + (memoryAvailable ? (memory.Private.ToUInt64() / 1048576d).ToString("F1") : "unavailable")
                    + "; managedMB=" + (GC.GetTotalMemory(false) / 1048576d).ToString("F1")
                    + "; gc0=" + (GC.CollectionCount(0) - lastGen0) + "; gc2=" + (GC.CollectionCount(2) - lastGen2)
                    + "; filteredCombatLogs=" + Interlocked.Exchange(ref suppressedLogCount, 0));
            }
            lastIoAt = now; lastIo = counters; lastGen0 = GC.CollectionCount(0); lastGen2 = GC.CollectionCount(2);
        }
        catch (Exception e) { ioUnavailable = true; Logger.LogWarning("Process I/O diagnostics unavailable: " + e.Message); }
    }
}
